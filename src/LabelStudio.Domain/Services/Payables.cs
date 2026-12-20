using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Services;

/// <summary>Uma conta e quanto dela foi pago.</summary>
/// <param name="PayableId">Conta.</param>
/// <param name="Amount">Valor pago nela.</param>
public sealed record PayableLine(int PayableId, decimal Amount);

/// <summary>Dados comuns a um pagamento de contas.</summary>
/// <param name="BatchId">Identifica o pagamento; mandar o mesmo duas vezes não o duplica.</param>
/// <param name="PaidOn">Dia em que foi pago, como o operador informou.</param>
/// <param name="Method">Como foi pago.</param>
/// <param name="Notes">Observações.</param>
/// <param name="Now">Momento do registro.</param>
/// <param name="Today">Dia de hoje na loja, para recusar datas futuras.</param>
/// <param name="User">Quem registrou.</param>
/// <param name="CashEntryId">Despesa lançada no caixa, quando o dinheiro saiu da gaveta.</param>
public sealed record PayableSettlement(
    Guid BatchId, DateOnly PaidOn, PaymentMethod Method, string Notes, DateTime Now, DateOnly Today, string User, int? CashEntryId = null);

/// <summary>
/// Regras das contas a pagar: dividir uma compra em parcelas, repetir uma despesa todo mês, pagar no todo ou em parte, estornar e cancelar.
/// Nada é apagado.
/// </summary>
public static class Payables
{
    /// <summary>Intervalos oferecidos entre os vencimentos; nulo é o mesmo dia de cada mês.</summary>
    public static IReadOnlyList<int?> Intervals { get; } = [null, 30, 15, 7];

    /// <summary>Vencimentos das parcelas: no mesmo dia dos meses seguintes (ou no último dia do mês), ou a cada tantos dias.</summary>
    public static IReadOnlyList<DateOnly> DueDates(DateOnly first, int count, int? intervalDays) =>
        [.. Enumerable.Range(0, Math.Clamp(count, 1, Payable.MaxInstallments))
            .Select(index => intervalDays is { } days ? first.AddDays(days * index) : first.AddMonths(index))];

    /// <summary>Valores das parcelas. Na divisão, os centavos que sobram vão nas primeiras.</summary>
    public static IReadOnlyList<decimal> Amounts(decimal amount, int count, InstallmentMode mode)
    {
        var installments = Math.Clamp(count, 1, Payable.MaxInstallments);
        return mode == InstallmentMode.Split
            ? Money.Allocate(Money.Round(amount), [.. Enumerable.Repeat(1m, installments)])
            : [.. Enumerable.Repeat(Money.Round(amount), installments)];
    }

    /// <summary>Monta as parcelas de uma conta lançada de uma vez, com os dados do modelo e o mesmo grupo.</summary>
    /// <param name="template">Dados comuns, com o valor e o primeiro vencimento.</param>
    /// <param name="count">Quantidade de parcelas.</param>
    /// <param name="mode">Se o valor é o total ou o de cada parcela.</param>
    /// <param name="intervalDays">Dias entre os vencimentos; nulo é todo mês.</param>
    public static IReadOnlyList<Payable> Plan(Payable template, int count, InstallmentMode mode, int? intervalDays)
    {
        ArgumentNullException.ThrowIfNull(template);
        var amounts = Amounts(template.Amount, count, mode);
        var dates = DueDates(template.DueOn, amounts.Count, intervalDays);
        var groupId = Guid.NewGuid();
        return [.. amounts.Select((amount, index) => new Payable
        {
            GroupId = groupId,
            SupplierId = template.SupplierId,
            Category = template.Category,
            Description = template.Description,
            Document = template.Document,
            Notes = template.Notes,
            InstallmentNumber = index + 1,
            InstallmentCount = amounts.Count,
            DueOn = dates[index],
            Amount = amount,
            CreatedAtUtc = template.CreatedAtUtc,
            RegisteredBy = template.RegisteredBy,
        })];
    }

    /// <summary>Formas aceitas para pagar uma conta: as do lado do cliente, como carnê e fiado, não servem.</summary>
    public static bool CanPayWith(PaymentMethod method) => method is not (PaymentMethod.Carne or PaymentMethod.StoreTab);

    /// <summary>
    /// Divide um valor entre as contas escolhidas, das que vencem antes às que vencem depois: o que não quita uma conta fica nela como
    /// pagamento parcial.
    /// </summary>
    public static IReadOnlyList<PayableLine> Allocate(IEnumerable<Payable> payables, decimal amount)
    {
        ArgumentNullException.ThrowIfNull(payables);
        var remaining = Money.Round(amount);
        var lines = new List<PayableLine>();
        foreach (var payable in payables.Where(item => item.IsOpen).OrderBy(item => item.DueOn).ThenBy(item => item.Id))
        {
            if (remaining <= 0)
            {
                break;
            }

            var paid = Math.Min(remaining, payable.Open);
            lines.Add(new PayableLine(payable.Id, paid));
            remaining -= paid;
        }

        return lines;
    }

    /// <summary>Registra o pagamento de uma ou mais contas.</summary>
    /// <returns>Os problemas que impediram o pagamento; vazio quando foi registrado ou já estava registrado.</returns>
    public static IReadOnlyList<ValidationIssue> Pay(IReadOnlyList<Payable> payables, IReadOnlyList<PayableLine> lines, PayableSettlement details)
    {
        ArgumentNullException.ThrowIfNull(payables);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(details);
        if (payables.Any(payable => payable.Payments.Any(payment => payment.BatchId == details.BatchId)))
        {
            // O mesmo pagamento enviado de novo, por um clique repetido ou uma falha depois de gravar.
            return [];
        }

        var notes = TextCleaner.Line(details.Notes);
        var chosen = lines.Where(line => line.Amount != 0).ToList();
        if (ValidatePayment(payables, chosen, details, notes) is { Count: > 0 } issues)
        {
            return issues;
        }

        foreach (var line in chosen)
        {
            var payable = payables.Single(candidate => candidate.Id == line.PayableId);
            var amount = Money.Round(line.Amount);
            payable.Payments.Add(new PayablePayment
            {
                BatchId = details.BatchId,
                PayableId = payable.Id,
                PaidOn = details.PaidOn,
                RegisteredAtUtc = details.Now,
                Amount = amount,
                Method = details.Method,
                CashEntryId = details.CashEntryId,
                Notes = notes,
                RegisteredBy = details.User,
            });
            payable.Paid += amount;
        }

        return [];
    }

    /// <summary>Estorna um pagamento lançado por engano, em todas as contas que ele pagou. O registro continua, marcado como estornado.</summary>
    public static IReadOnlyList<ValidationIssue> Reverse(IReadOnlyList<Payable> payables, Guid batchId, string reason, DateTime now, string user)
    {
        ArgumentNullException.ThrowIfNull(payables);
        var justification = TextCleaner.Line(reason);
        var payments = payables
            .SelectMany(payable => payable.Payments.Where(payment => payment.BatchId == batchId && payment.IsActive).Select(payment => (Payable: payable, Payment: payment)))
            .ToList();
        if (payments.Count == 0)
        {
            return [ValidationIssue.Error("payable.reverse.missing", "Este pagamento já foi estornado.")];
        }

        if (justification.Length == 0)
        {
            return [ValidationIssue.Error("payable.reverse.reason", "Explique por que o pagamento está sendo estornado.")];
        }

        foreach (var (payable, payment) in payments)
        {
            payment.ReversedAtUtc = now;
            payment.ReversedBy = user;
            payment.ReversalReason = Limit(justification, Payable.ReasonMaxLength);
            payable.Paid -= payment.Amount;
        }

        return [];
    }

    /// <summary>Cancela uma conta lançada por engano ou desistida. O motivo é opcional; uma conta com pagamentos precisa ser estornada antes.</summary>
    public static IReadOnlyList<ValidationIssue> Cancel(Payable payable, string reason, DateTime now, string user)
    {
        ArgumentNullException.ThrowIfNull(payable);
        if (payable.IsCancelled)
        {
            return [ValidationIssue.Error("payable.cancel.done", "Esta conta já foi cancelada.")];
        }

        if (payable.Payments.Exists(payment => payment.IsActive))
        {
            return [ValidationIssue.Error("payable.cancel.paid", $"A conta {Describe(payable)} tem pagamentos. Estorne-os antes de cancelar.")];
        }

        payable.CancelledAtUtc = now;
        payable.CancelledBy = user;
        payable.CancellationReason = Limit(TextCleaner.Line(reason), Payable.ReasonMaxLength);
        return [];
    }

    /// <summary>Passa para a conta gravada o que pode mudar depois do lançamento. Os pagamentos e a parcela ficam como estão.</summary>
    /// <returns>Os problemas que impediram a alteração; vazio quando ela pode ser gravada.</returns>
    public static IReadOnlyList<ValidationIssue> Change(Payable stored, Payable edited)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(edited);
        if (stored.IsCancelled)
        {
            return [ValidationIssue.Error("payable.change.cancelled", "Esta conta foi cancelada e não pode mais ser alterada.")];
        }

        stored.SupplierId = edited.SupplierId;
        stored.Category = edited.Category;
        stored.Description = edited.Description;
        stored.Document = edited.Document;
        stored.DueOn = edited.DueOn;
        stored.Amount = edited.Amount;
        stored.Notes = edited.Notes;
        Normalize(stored);
        return PayableValidator.Validate(stored);
    }

    /// <summary>Limpa os textos digitados.</summary>
    public static void Normalize(Payable payable)
    {
        ArgumentNullException.ThrowIfNull(payable);
        payable.Description = TextCleaner.Line(payable.Description);
        payable.Document = TextCleaner.Line(payable.Document);
        payable.Notes = TextCleaner.Paragraph(payable.Notes);
    }

    /// <summary>A conta como a loja a conhece, como "Aluguel e condomínio 2/12" ou "Nota 1234 · Calçados Sul 1/3".</summary>
    public static string Describe(Payable payable)
    {
        ArgumentNullException.ThrowIfNull(payable);
        return payable.IsInstallment ? $"{payable.Title} {payable.InstallmentText}" : payable.Title;
    }

    private static List<ValidationIssue> ValidatePayment(IReadOnlyList<Payable> payables, List<PayableLine> lines, PayableSettlement details, string notes)
    {
        var issues = new List<ValidationIssue>();
        if (lines.Count == 0)
        {
            issues.Add(ValidationIssue.Error("payable.payment.empty", "Informe quanto foi pago."));
            return issues;
        }

        if (lines.DistinctBy(line => line.PayableId).Count() != lines.Count)
        {
            issues.Add(ValidationIssue.Error("payable.payment.repeated", "A mesma conta aparece mais de uma vez no pagamento."));
        }

        if (details.PaidOn > details.Today)
        {
            issues.Add(ValidationIssue.Error("payable.payment.future", "A data do pagamento não pode ser depois de hoje."));
        }
        else if (details.PaidOn.Year < PayableValidator.FirstYear)
        {
            issues.Add(ValidationIssue.Error("payable.payment.date", "Confira a data do pagamento."));
        }

        if (!Enum.IsDefined(details.Method) || !CanPayWith(details.Method))
        {
            issues.Add(ValidationIssue.Error("payable.payment.method", "Escolha como a conta foi paga."));
        }

        if (details.CashEntryId is not null && details.Method != PaymentMethod.Cash)
        {
            issues.Add(ValidationIssue.Error("payable.payment.cash", "Só o pagamento em dinheiro pode sair da gaveta do caixa."));
        }

        FieldRules.MaxLength(issues, "payable.payment.notes", "As observações", notes, PayablePayment.NotesMaxLength);
        foreach (var line in lines)
        {
            if (payables.FirstOrDefault(candidate => candidate.Id == line.PayableId) is not { } payable)
            {
                issues.Add(ValidationIssue.Error("payable.payment.missing", "Uma das contas escolhidas não existe mais."));
            }
            else if (payable.IsCancelled)
            {
                issues.Add(ValidationIssue.Error("payable.payment.cancelled", $"A conta {Describe(payable)} foi cancelada."));
            }
            else if (line.Amount < 0 || Money.Round(line.Amount) != line.Amount)
            {
                issues.Add(ValidationIssue.Error("payable.payment.amount", $"Confira o valor pago da conta {Describe(payable)}."));
            }
            else if (line.Amount > payable.Open)
            {
                issues.Add(ValidationIssue.Error(
                    "payable.payment.excess", $"A conta {Describe(payable)} tem só {BrazilianFormat.Money(payable.Open)} em aberto."));
            }
        }

        return issues;
    }

    private static string Limit(string text, int maxLength) => text.Length > maxLength ? text[..maxLength] : text;
}
