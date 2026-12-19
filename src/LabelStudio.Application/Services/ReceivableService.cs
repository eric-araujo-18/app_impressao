using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>
/// Contas a receber: parcelas do carnê, fiado, boletos, cheques e tudo o que ficou para depois numa venda. Como nas vendas, é o
/// operador quem informa o que recebeu; nada é cobrado nem conferido com bancos.
/// </summary>
public interface IReceivableService
{
    Task<ReceivableList> SearchAsync(ReceivableFilter filter, CancellationToken cancellationToken = default);

    /// <summary>Registra o pagamento de parcelas. Repetir o mesmo recebimento não o duplica.</summary>
    Task<OperationResult<ReceiptBatch>> ReceiveAsync(ReceiptDraft draft, CancellationToken cancellationToken = default);

    /// <summary>Estorna um recebimento lançado por engano, em todas as parcelas que ele pagou.</summary>
    Task<OperationResult> ReverseAsync(Guid batchId, string reason, CancellationToken cancellationToken = default);

    /// <summary>Um recebimento gravado, para o comprovante.</summary>
    Task<ReceiptBatch?> FindBatchAsync(Guid batchId, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IReceivableService"/>
public sealed class ReceivableService(ISaleRepository sales, StoreEvents events, AccessControl access, TimeProvider clock) : IReceivableService
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    public async Task<ReceivableList> SearchAsync(ReceivableFilter filter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var today = Today;
        var found = await sales.GetReceivablesAsync(filter, cancellationToken);
        var items = found
            .SelectMany(sale => Receivables.Build(sale, today, clock.LocalTimeZone))
            .Where(item => filter.Method is not { } method || item.Payment.Method == method)
            .Where(item => filter.Due.From is not { } from || item.DueDate >= from)
            .Where(item => filter.Due.To is not { } to || item.DueDate <= to)
            .Where(item => Matches(item, filter.View, today))
            .OrderBy(item => item.DueDate)
            .ThenBy(item => item.Sale.Number)
            .ThenBy(item => item.Payment.Position)
            .ToList();
        return new ReceivableList(items);
    }

    public async Task<OperationResult<ReceiptBatch>> ReceiveAsync(ReceiptDraft draft, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (await access.DemandAsync(AccessRight.RegisterSales, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<ReceiptBatch>(denied.Issues);
        }

        if (draft.Lines.Count == 0)
        {
            return Operation.Failure<ReceiptBatch>("receipt.empty", "Escolha as parcelas que o cliente pagou.");
        }

        var details = new ReceiptDetails(
            draft.BatchId,
            draft.ReceivedOn,
            draft.Method,
            draft.Notes,
            clock.GetUtcNow().UtcDateTime,
            Today,
            access.RecordName(Sale.PersonMaxLength));
        var result = await sales.ChangeManyAsync(
            [.. draft.Lines.Select(line => line.SaleId).Distinct()],
            changed => Receivables.Receive(changed, draft.Lines, details, clock.LocalTimeZone),
            cancellationToken);
        if (!result.Succeeded)
        {
            return Operation.Failure<ReceiptBatch>(result.Issues);
        }

        events.NotifyChanged();
        return Operation.Success(CreateBatch(draft.BatchId, result.Value!));
    }

    public async Task<OperationResult> ReverseAsync(Guid batchId, string reason, CancellationToken cancellationToken = default)
    {
        if (await access.DemandAsync(AccessRight.CancelSales, cancellationToken) is { Succeeded: false } denied)
        {
            return denied;
        }

        var ids = await sales.FindByReceiptAsync(batchId, cancellationToken);
        if (ids.Count == 0)
        {
            return OperationResult.Failure("receipt.missing", "Este recebimento não foi encontrado.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var user = access.RecordName(Sale.PersonMaxLength);
        var result = await sales.ChangeManyAsync(ids, changed => Receivables.Reverse(changed, batchId, reason, now, user), cancellationToken);
        if (!result.Succeeded)
        {
            return OperationResult.Failure(result.Issues);
        }

        events.NotifyChanged();
        return OperationResult.Success;
    }

    public async Task<ReceiptBatch?> FindBatchAsync(Guid batchId, CancellationToken cancellationToken = default)
    {
        var found = new List<Sale>();
        foreach (var id in await sales.FindByReceiptAsync(batchId, cancellationToken))
        {
            if (await sales.FindAsync(id, cancellationToken) is { } sale)
            {
                found.Add(sale);
            }
        }

        var batch = CreateBatch(batchId, found);
        return batch.Lines.Count == 0 ? null : batch;
    }

    private static bool Matches(Receivable item, ReceivableView view, DateOnly today) => view switch
    {
        ReceivableView.OnTime => item.IsOpen && item.DueDate >= today,
        ReceivableView.Overdue => item.IsOpen && item.DueDate < today,
        ReceivableView.Partial => item.IsPartial,
        ReceivableView.Received => !item.IsOpen,
        ReceivableView.All => true,
        _ => item.IsOpen,
    };

    private ReceiptBatch CreateBatch(Guid batchId, IReadOnlyList<Sale> found)
    {
        var today = Today;
        var lines = new List<ReceiptBatchLine>();
        foreach (var sale in found.OrderBy(sale => sale.Number))
        {
            var open = Receivables.Build(sale, today, clock.LocalTimeZone).ToDictionary(item => item.Payment.Id, item => item.Open);
            lines.AddRange(sale.Payments
                .SelectMany(payment => payment.Receipts.Where(receipt => receipt.BatchId == batchId).Select(receipt => (Payment: payment, Receipt: receipt)))
                .Select(entry => new ReceiptBatchLine(sale, entry.Payment, entry.Receipt, open.GetValueOrDefault(entry.Payment.Id))));
        }

        return new ReceiptBatch(batchId, lines);
    }
}
