using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>
/// Contas a pagar: compras de fornecedores em parcelas e despesas da loja, como aluguel e energia. Como no resto do StockManager, é o
/// operador quem informa o que pagou; nada é pago nem conferido com bancos.
/// </summary>
public interface IPayableService
{
    Task<PayableList> SearchAsync(PayableFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Contas vencidas e as que vencem nos próximos dias, para a tela inicial.</summary>
    Task<PayableSummary> SummarizeAsync(CancellationToken cancellationToken = default);

    /// <summary>Lança uma conta, em uma ou mais parcelas.</summary>
    Task<OperationResult<IReadOnlyList<Payable>>> AddAsync(PayableDraft draft, CancellationToken cancellationToken = default);

    /// <summary>Muda o fornecedor, a categoria, os textos, o vencimento ou o valor de uma conta que não foi cancelada.</summary>
    Task<OperationResult<Payable>> UpdateAsync(Payable edited, CancellationToken cancellationToken = default);

    /// <summary>Registra o pagamento de contas. Repetir o mesmo pagamento não o duplica.</summary>
    Task<OperationResult<IReadOnlyList<Payable>>> PayAsync(PaymentDraft draft, CancellationToken cancellationToken = default);

    /// <summary>Estorna um pagamento lançado por engano, em todas as contas que ele pagou.</summary>
    Task<OperationResult> ReverseAsync(Guid batchId, string reason, CancellationToken cancellationToken = default);

    /// <summary>Cancela uma conta lançada por engano ou desistida; com pagamentos, eles precisam ser estornados antes.</summary>
    Task<OperationResult> CancelAsync(int id, string reason, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IPayableService"/>
public sealed class PayableService(IPayableRepository payables, StoreEvents events, AccessControl access, TimeProvider clock) : IPayableService
{
    /// <summary>Código da recusa quando o dinheiro sairia da gaveta com o caixa fechado.</summary>
    public const string ClosedCode = "payable.cash.closed";

    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    public async Task<PayableList> SearchAsync(PayableFilter filter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var today = Today;
        return new PayableList(await payables.SearchAsync(filter, today, clock.LocalTimeZone, cancellationToken), today);
    }

    public async Task<PayableSummary> SummarizeAsync(CancellationToken cancellationToken = default)
    {
        var today = Today;
        var open = await payables.SearchAsync(
            new PayableFilter { View = PayableView.Open, Period = new DateRange(To: today.AddDays(PayableSummary.DueSoonDays - 1)) },
            today,
            clock.LocalTimeZone,
            cancellationToken);
        var overdue = open.Where(payable => payable.DueOn < today).ToList();
        var soon = open.Where(payable => payable.DueOn >= today).ToList();
        return new PayableSummary(overdue.Sum(payable => payable.Open), overdue.Count, soon.Sum(payable => payable.Open), soon.Count);
    }

    public async Task<OperationResult<IReadOnlyList<Payable>>> AddAsync(PayableDraft draft, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (await access.DemandAsync(AccessRight.ManagePayables, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<IReadOnlyList<Payable>>(denied.Issues);
        }

        if (draft.Installments is < 1 or > Payable.MaxInstallments)
        {
            return Operation.Failure<IReadOnlyList<Payable>>("payable.installments", $"Uma conta pode ter de 1 a {Payable.MaxInstallments} parcelas.");
        }

        if (draft.Mode == InstallmentMode.Split && draft.Amount > 0 && draft.Amount < draft.Installments * 0.01m)
        {
            return Operation.Failure<IReadOnlyList<Payable>>("payable.amount.split", "O valor é pequeno demais para tantas parcelas.");
        }

        var template = new Payable
        {
            SupplierId = draft.SupplierId,
            Category = draft.Category,
            Description = draft.Description,
            Document = draft.Document,
            Amount = draft.Amount,
            DueOn = draft.FirstDueOn,
            Notes = draft.Notes,
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime,
            RegisteredBy = access.RecordName(Sale.PersonMaxLength),
        };
        Payables.Normalize(template);
        var planned = Payables.Plan(template, draft.Installments, draft.Mode, draft.IntervalDays);
        var issues = planned.SelectMany(PayableValidator.Validate).DistinctBy(issue => issue.Code).ToList();
        if (issues.HasErrors())
        {
            return Operation.Failure<IReadOnlyList<Payable>>(issues);
        }

        var saved = await payables.AddAsync(planned, cancellationToken);
        events.NotifyChanged();
        return Operation.Success(saved);
    }

    public async Task<OperationResult<Payable>> UpdateAsync(Payable edited, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(edited);
        if (await access.DemandAsync(AccessRight.ManagePayables, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<Payable>(denied.Issues);
        }

        var result = await payables.ChangeAsync([edited.Id], found => found is [var stored] ? Payables.Change(stored, edited) : Missing(), cancellationToken);
        if (!result.Succeeded)
        {
            return Operation.Failure<Payable>(result.Issues);
        }

        events.NotifyChanged();
        return Operation.Success(result.Value![0]);
    }

    public async Task<OperationResult<IReadOnlyList<Payable>>> PayAsync(PaymentDraft draft, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (await access.DemandAsync(AccessRight.ManagePayables, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<IReadOnlyList<Payable>>(denied.Issues);
        }

        var lines = draft.Lines.Where(line => line.Amount != 0).ToList();
        if (lines.Count == 0)
        {
            return Operation.Failure<IReadOnlyList<Payable>>("payable.payment.empty", "Informe quanto foi pago.");
        }

        var fromDrawer = draft.FromCashRegister && draft.Method == PaymentMethod.Cash;
        if (fromDrawer && await access.DemandAsync(AccessRight.OperateCashRegister, cancellationToken) is { Succeeded: false } cashDenied)
        {
            return Operation.Failure<IReadOnlyList<Payable>>(cashDenied.Issues);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var user = access.RecordName(Sale.PersonMaxLength);
        var ids = lines.Select(line => line.PayableId).Distinct().ToList();
        CashEntry? expense = null;
        if (fromDrawer)
        {
            var known = await payables.FindAsync(ids, cancellationToken);
            expense = new CashEntry
            {
                Kind = CashEntryKind.Expense,
                Amount = Money.Round(lines.Sum(line => line.Amount)),
                Description = DescribeExpense(known),
                OccurredAtUtc = now,
                RegisteredBy = user,
            };
        }

        var result = await payables.PayAsync(
            ids,
            draft.BatchId,
            expense,
            (found, cashEntryId) => Payables.Pay(
                found, lines, new PayableSettlement(draft.BatchId, draft.PaidOn, draft.Method, draft.Notes, now, Today, user, cashEntryId)),
            cancellationToken);
        if (!result.Succeeded)
        {
            return result;
        }

        events.NotifyChanged();
        return result;
    }

    public async Task<OperationResult> ReverseAsync(Guid batchId, string reason, CancellationToken cancellationToken = default)
    {
        if (await access.DemandAsync(AccessRight.ManagePayables, cancellationToken) is { Succeeded: false } denied)
        {
            return denied;
        }

        var ids = await payables.FindByPaymentAsync(batchId, cancellationToken);
        if (ids.Count == 0)
        {
            return OperationResult.Failure("payable.reverse.missing", "Este pagamento não foi encontrado.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var user = access.RecordName(Sale.PersonMaxLength);
        var result = await payables.ChangeAsync(ids, found => Payables.Reverse(found, batchId, reason, now, user), cancellationToken);
        if (!result.Succeeded)
        {
            return OperationResult.Failure(result.Issues);
        }

        events.NotifyChanged();
        return OperationResult.Success;
    }

    public async Task<OperationResult> CancelAsync(int id, string reason, CancellationToken cancellationToken = default)
    {
        if (await access.DemandAsync(AccessRight.ManagePayables, cancellationToken) is { Succeeded: false } denied)
        {
            return denied;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var user = access.RecordName(Sale.PersonMaxLength);
        var result = await payables.ChangeAsync([id], found => found is [var payable] ? Payables.Cancel(payable, reason, now, user) : Missing(), cancellationToken);
        if (!result.Succeeded)
        {
            return OperationResult.Failure(result.Issues);
        }

        events.NotifyChanged();
        return OperationResult.Success;
    }

    /// <summary>Texto da despesa no caixa, como "Conta paga: Energia elétrica" ou "Contas pagas: Aluguel 2/12, Energia elétrica".</summary>
    private static string DescribeExpense(IReadOnlyList<Payable> paid)
    {
        var names = string.Join(", ", paid.Select(payable =>
            payable.SupplierName.Length > 0 && payable.Description.Length == 0 ? $"{payable.SupplierName} {(payable.IsInstallment ? payable.InstallmentText : string.Empty)}".TrimEnd() : Payables.Describe(payable)));
        var text = (paid.Count == 1 ? "Conta paga: " : "Contas pagas: ") + names;
        return text.Length > CashEntry.DescriptionMaxLength ? text[..(CashEntry.DescriptionMaxLength - 1)] + "…" : text;
    }

    private static IReadOnlyList<ValidationIssue> Missing() => [ValidationIssue.Error("payable.missing", "Esta conta não existe mais.")];
}
