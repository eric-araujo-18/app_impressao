using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="IPayableRepository"/>
public sealed class PayableRepository(IDbContextFactory<LabelStudioDbContext> contexts) : IPayableRepository
{
    public async Task<IReadOnlyList<Payable>> SearchAsync(
        PayableFilter filter, DateOnly today, TimeZoneInfo zone, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var query = Filter(context.Payables.AsNoTracking(), filter, today, zone);
        var found = await query
            .Include(payable => payable.Supplier)
            .Include(payable => payable.Payments)
            .OrderBy(payable => payable.DueOn)
            .ThenBy(payable => payable.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        // O texto é procurado depois, sem diferenciar acentos: são poucas contas, e o nome do fornecedor pode ter mudado.
        var words = SearchText.Normalize(filter.Text ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0 ? found : [.. found.Where(payable => Matches(payable, words))];
    }

    public async Task<IReadOnlyList<Payable>> FindAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await Load(context.Payables.AsNoTracking(), ids).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<int>> FindByPaymentAsync(Guid batchId, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.PayablePayments
            .Where(payment => payment.BatchId == batchId)
            .Select(payment => payment.PayableId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Payable>> AddAsync(IReadOnlyList<Payable> payables, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(payables);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        foreach (var payable in payables)
        {
            payable.Supplier = null;
            context.Payables.Add(payable);
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await FindAsync([.. payables.Select(payable => payable.Id)], cancellationToken);
    }

    public async Task<OperationResult<IReadOnlyList<Payable>>> ChangeAsync(
        IReadOnlyCollection<int> ids, Func<IReadOnlyList<Payable>, IReadOnlyList<ValidationIssue>> change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(change);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var found = await Load(context.Payables, ids).ToListAsync(cancellationToken);
        if (found.Count != ids.Distinct().Count())
        {
            return Missing();
        }

        var issues = change(found);
        if (issues.HasErrors())
        {
            return Operation.Failure<IReadOnlyList<Payable>>(issues);
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Operation.Success(await FindAsync(ids, cancellationToken));
    }

    public async Task<OperationResult<IReadOnlyList<Payable>>> PayAsync(
        IReadOnlyCollection<int> ids,
        Guid batchId,
        CashEntry? fromDrawer,
        Func<IReadOnlyList<Payable>, int?, IReadOnlyList<ValidationIssue>> pay,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(pay);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var found = await Load(context.Payables, ids).ToListAsync(cancellationToken);
        if (found.Count != ids.Distinct().Count())
        {
            return Missing();
        }

        if (found.Any(payable => payable.Payments.Exists(payment => payment.BatchId == batchId)))
        {
            // O mesmo pagamento enviado de novo: nada muda, e a gaveta não perde o dinheiro duas vezes.
            return Operation.Success(await FindAsync(ids, cancellationToken));
        }

        int? cashEntryId = null;
        if (fromDrawer is not null)
        {
            var session = await context.CashSessions
                .Where(candidate => candidate.ClosedAtUtc == null)
                .Select(candidate => (int?)candidate.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (session is not { } open)
            {
                return Operation.Failure<IReadOnlyList<Payable>>(
                    PayableService.ClosedCode, "O caixa está fechado. Abra o caixa para tirar o dinheiro da gaveta, ou desmarque essa opção.");
            }

            fromDrawer.CashSessionId = open;
            context.CashEntries.Add(fromDrawer);
            await context.SaveChangesAsync(cancellationToken);
            cashEntryId = fromDrawer.Id;
        }

        var issues = pay(found, cashEntryId);
        if (issues.HasErrors())
        {
            return Operation.Failure<IReadOnlyList<Payable>>(issues);
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Operation.Success(await FindAsync(ids, cancellationToken));
    }

    private static IQueryable<Payable> Load(IQueryable<Payable> payables, IReadOnlyCollection<int> ids) => payables
        .Include(payable => payable.Supplier)
        .Include(payable => payable.Payments)
        .Where(payable => ids.Contains(payable.Id))
        .OrderBy(payable => payable.DueOn)
        .ThenBy(payable => payable.Id)
        .AsSplitQuery();

    private static IQueryable<Payable> Filter(IQueryable<Payable> query, PayableFilter filter, DateOnly today, TimeZoneInfo zone)
    {
        if (filter.SupplierId is { } supplier)
        {
            query = query.Where(payable => payable.SupplierId == supplier);
        }

        if (filter.Category is { } category)
        {
            query = query.Where(payable => payable.Category == category);
        }

        query = filter.View switch
        {
            PayableView.OnTime => query.Where(payable => payable.CancelledAtUtc == null && payable.Paid < payable.Amount && payable.DueOn >= today),
            PayableView.Overdue => query.Where(payable => payable.CancelledAtUtc == null && payable.Paid < payable.Amount && payable.DueOn < today),
            PayableView.Partial => query.Where(payable => payable.CancelledAtUtc == null && payable.Paid < payable.Amount && payable.Paid > 0),
            PayableView.Paid => query.Where(payable => payable.CancelledAtUtc == null && payable.Paid >= payable.Amount),
            PayableView.Cancelled => query.Where(payable => payable.CancelledAtUtc != null),
            PayableView.All => query,
            _ => query.Where(payable => payable.CancelledAtUtc == null && payable.Paid < payable.Amount),
        };

        var (from, to) = (filter.Period.From, filter.Period.To);
        switch (filter.DateKind)
        {
            case PayableDate.Paid when from is not null || to is not null:
                query = query.Where(payable => payable.Payments.Any(payment => payment.ReversedAtUtc == null
                    && (from == null || payment.PaidOn >= from)
                    && (to == null || payment.PaidOn <= to)));
                break;
            case PayableDate.Created:
                var start = filter.Period.GetStartUtc(zone);
                var end = filter.Period.GetEndUtc(zone);
                query = query.Where(payable => (start == null || payable.CreatedAtUtc >= start) && (end == null || payable.CreatedAtUtc < end));
                break;
            case PayableDate.Due:
                query = query.Where(payable => (from == null || payable.DueOn >= from) && (to == null || payable.DueOn <= to));
                break;
        }

        return query;
    }

    private static bool Matches(Payable payable, string[] words)
    {
        var text = SearchText.Join(payable.Description, payable.Document, payable.SupplierName, payable.Category.ToDisplayName(), payable.Notes);
        return words.All(word => text.Contains(word, StringComparison.Ordinal));
    }

    private static OperationResult<IReadOnlyList<Payable>> Missing() =>
        Operation.Failure<IReadOnlyList<Payable>>("payable.missing", "Uma das contas não existe mais. Atualize a lista e tente de novo.");
}
