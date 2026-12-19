using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="ISaleRepository"/>
public sealed class SaleRepository(IDbContextFactory<LabelStudioDbContext> contexts, TimeProvider clock) : ISaleRepository
{
    public async Task<PagedResult<Sale>> SearchAsync(SaleFilter filter, PageRequest page, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var query = Filter(context.Sales.AsNoTracking(), filter);

        // Com as devoluções, a ficha do cliente mostra tudo o que aconteceu com cada venda.
        var items = await WithDetails(query)
            .OrderByDescending(sale => sale.Number)
            .Skip(page.Skip)
            .Take(page.Size)
            .ToListAsync(cancellationToken);
        return new PagedResult<Sale>(items, await query.CountAsync(cancellationToken));
    }

    public async Task<SaleSummary> SummarizeAsync(SaleFilter filter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);

        // As contas são as mesmas da venda aberta: repeti-las em SQL deixaria duas regras para manter iguais.
        var sales = await Filter(context.Sales.AsNoTracking(), filter)
            .Where(sale => sale.Status != SaleStatus.Cancelled)
            .Include(sale => sale.Payments)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        return new SaleSummary(
            sales.Count,
            sales.Sum(sale => sale.NetTotal),
            sales.Sum(sale => sale.NetReceived),
            sales.Sum(sale => sale.Outstanding),
            sales.Sum(sale => sale.TotalDiscount),
            sales.Count == 0 ? null : sales.Max(sale => sale.SoldAtUtc));
    }

    public async Task<Sale?> FindAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await LoadAsync(context, id, cancellationToken);
    }

    public async Task<OperationResult<Sale>> RegisterAsync(SaleRegistration registration, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(registration);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var existing = await context.Sales
            .Where(sale => sale.PublicId == registration.PublicId)
            .Select(sale => (int?)sale.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (existing is { } recorded)
        {
            return Operation.Success((await LoadAsync(context, recorded, cancellationToken))!);
        }

        var products = await context.Products
            .AsNoTracking()
            .Include(product => product.Family)
            .Where(product => registration.ProductIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);
        var customer = registration.CustomerId is { } customerId
            ? await context.Customers.AsNoTracking().FirstOrDefaultAsync(candidate => candidate.Id == customerId, cancellationToken)
            : null;
        var created = registration.Create(new SaleContext(products, customer));
        if (!created.Succeeded)
        {
            return created;
        }

        var sale = created.Value!;
        sale.Number = await NumberSequences.NextAsync(context, NumberSequence.Sale, cancellationToken);
        context.Add(sale);
        context.SetSearchText(sale, sale.NumberText, sale.CustomerName);
        await context.SaveChangesAsync(cancellationToken);
        context.ChangeTracker.Clear();
        var issues = await StockLedger.ApplyAsync(
            context, SaleOperations.CreateExits(sale), registration.AllowsNegativeStock, cancellationToken);
        if (issues.HasErrors())
        {
            return Operation.Failure<Sale>(issues);
        }

        await transaction.CommitAsync(cancellationToken);
        return Operation.Success((await FindAsync(sale.Id, cancellationToken))!);
    }

    public async Task<OperationResult<Sale>> ChangeAsync(int id, Func<Sale, SaleChange> change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(change);
        var result = await ChangeManyAsync([id], sales => change(sales[0]), cancellationToken);
        return result.Succeeded ? Operation.Success(result.Value![0]) : Operation.Failure<Sale>(result.Issues);
    }

    public async Task<OperationResult<IReadOnlyList<Sale>>> ChangeManyAsync(
        IReadOnlyCollection<int> ids, Func<IReadOnlyList<Sale>, SaleChange> change, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(change);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var sales = await WithDetails(context.Sales).Where(candidate => ids.Contains(candidate.Id)).ToListAsync(cancellationToken);
        if (sales.Count != ids.Distinct().Count())
        {
            return Operation.Failure<IReadOnlyList<Sale>>("sale.missing", "Esta venda não foi encontrada.");
        }

        var ordered = ids.Distinct().Select(id => sales.Single(sale => sale.Id == id)).ToList();
        var result = change(ordered);
        if (result.Issues.HasErrors())
        {
            return Operation.Failure<IReadOnlyList<Sale>>(result.Issues);
        }

        await context.SaveChangesAsync(cancellationToken);
        context.ChangeTracker.Clear();
        if (result.Movements.Count > 0)
        {
            // Devoluções e cancelamentos só aumentam o saldo; a peça avariada entra e sai na mesma operação.
            var issues = await StockLedger.ApplyAsync(context, result.Movements, allowsNegative: true, cancellationToken);
            if (issues.HasErrors())
            {
                return Operation.Failure<IReadOnlyList<Sale>>(issues);
            }
        }

        await transaction.CommitAsync(cancellationToken);
        var changed = new List<Sale>();
        foreach (var id in ordered.Select(sale => sale.Id))
        {
            changed.Add((await FindAsync(id, cancellationToken))!);
        }

        return Operation.Success<IReadOnlyList<Sale>>(changed);
    }

    public async Task<IReadOnlyList<Sale>> GetReceivablesAsync(ReceivableFilter filter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var query = context.Sales.AsNoTracking()
            .MatchingText(filter.Text)
            .Where(sale => sale.Status != SaleStatus.Cancelled)
            .Where(sale => sale.Payments.Any(payment =>
                payment.DueDate != null || payment.Amount > payment.ReceivedAmount || payment.Receipts.Count > 0
                || payment.Method == PaymentMethod.BankSlip || payment.Method == PaymentMethod.Carne
                || payment.Method == PaymentMethod.Cheque || payment.Method == PaymentMethod.StoreTab));
        if (filter.SaleId is { } saleId)
        {
            query = query.Where(sale => sale.Id == saleId);
        }

        if (filter.CustomerId is { } customerId)
        {
            query = query.Where(sale => sale.CustomerId == customerId);
        }

        if (filter.Method is { } method)
        {
            query = query.Where(sale => sale.Payments.Any(payment => payment.Method == method));
        }

        // Vendas quitadas só interessam quando a tela pede as recebidas; as demais situações são de quem ainda deve.
        if (filter.View is not (ReceivableView.Received or ReceivableView.All))
        {
            query = query.Where(sale => sale.PaymentStatus == PaymentStatus.Pending || sale.PaymentStatus == PaymentStatus.PartiallyPaid);
        }

        if (filter.Due.From is { } from)
        {
            query = query.Where(sale => sale.Payments.Any(payment => payment.DueDate == null || payment.DueDate >= from));
        }

        if (filter.Due.To is { } to)
        {
            query = query.Where(sale => sale.Payments.Any(payment => payment.DueDate == null || payment.DueDate <= to));
        }

        return await WithDetails(query).Include(sale => sale.Customer).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<int>> FindByReceiptAsync(Guid batchId, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.PaymentReceipts
            .Where(receipt => receipt.BatchId == batchId)
            .Select(receipt => receipt.SaleId)
            .Distinct()
            .OrderBy(id => id)
            .ToListAsync(cancellationToken);
    }

    public async Task<CashActivity> GetCashActivityAsync(DateTime fromUtc, DateTime? toUtc, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        // O fim entra: o que foi registrado no mesmo instante do fechamento estava na conta do caixa fechado.
        var end = toUtc ?? DateTime.MaxValue;
        var sales = await context.Sales.AsNoTracking()
            .Where(sale => sale.SoldAtUtc >= fromUtc && sale.SoldAtUtc <= end)
            .Include(sale => sale.Payments).ThenInclude(payment => payment.Receipts)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        var receipts = await context.PaymentReceipts.AsNoTracking()
            .Where(receipt => receipt.ReversedAtUtc == null && receipt.RegisteredAtUtc >= fromUtc && receipt.RegisteredAtUtc <= end)
            .ToListAsync(cancellationToken);

        // Devoluções com dinheiro de volta e cancelamentos de vendas que já tinham recebido algo.
        var returned = await context.Set<SaleReturn>().AsNoTracking()
            .Where(saleReturn => saleReturn.ReturnedAtUtc >= fromUtc && saleReturn.ReturnedAtUtc <= end)
            .Select(saleReturn => saleReturn.RefundAmount)
            .ToListAsync(cancellationToken);
        var cancelled = await context.Sales.AsNoTracking()
            .Where(sale => sale.CancelledAtUtc >= fromUtc && sale.CancelledAtUtc <= end)
            .Select(sale => new { sale.RefundedTotal, Returned = sale.Returns.Select(saleReturn => saleReturn.RefundAmount).ToList() })
            .ToListAsync(cancellationToken);
        var refunds = returned.Sum() + cancelled.Sum(sale => sale.RefundedTotal - sale.Returned.Sum());
        return new CashActivity(sales, receipts, refunds);
    }

    public async Task<IReadOnlyDictionary<int, DateTime>> GetLastSoldAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var sold = await context.SaleItems
            .AsNoTracking()
            .Join(
                context.Sales.Where(sale => sale.Status != SaleStatus.Cancelled),
                item => item.SaleId,
                sale => sale.Id,
                (item, sale) => new { item.ProductId, sale.SoldAtUtc })
            .ToListAsync(cancellationToken);
        return sold.GroupBy(entry => entry.ProductId).ToDictionary(group => group.Key, group => group.Max(entry => entry.SoldAtUtc));
    }

    private static Task<Sale?> LoadAsync(LabelStudioDbContext context, int id, CancellationToken cancellationToken) =>
        WithDetails(context.Sales.AsNoTracking()).Include(sale => sale.Customer).FirstOrDefaultAsync(sale => sale.Id == id, cancellationToken);

    private static IQueryable<Sale> WithDetails(IQueryable<Sale> sales) => sales
        .Include(sale => sale.Items.OrderBy(item => item.Position))
        .Include(sale => sale.Payments.OrderBy(payment => payment.Position)).ThenInclude(payment => payment.Receipts.OrderBy(receipt => receipt.Id))
        .Include(sale => sale.Returns.OrderBy(saleReturn => saleReturn.Id)).ThenInclude(saleReturn => saleReturn.Items)
        .AsSplitQuery();

    private IQueryable<Sale> Filter(IQueryable<Sale> sales, SaleFilter filter)
    {
        var query = sales.MatchingText(filter.Text);
        if (filter.CustomerId is { } customer)
        {
            query = query.Where(sale => sale.CustomerId == customer);
        }

        if (filter.FamilyId is { } family)
        {
            query = query.Where(sale => sale.Items.Any(item => item.Product!.FamilyId == family));
        }

        if (filter.CategoryId is { } category)
        {
            query = query.Where(sale => sale.Items.Any(item =>
                item.Product!.Family!.CategoryId == category || item.Product.Family.Category!.ParentId == category));
        }

        if (filter.Method is { } method)
        {
            query = query.Where(sale => sale.Payments.Any(payment => payment.Method == method));
        }

        if (filter.PaymentStatus is { } paymentStatus)
        {
            query = query.Where(sale => sale.PaymentStatus == paymentStatus);
        }

        if (filter.Status is { } status)
        {
            query = query.Where(sale => sale.Status == status);
        }

        if (filter.Period.GetStartUtc(clock.LocalTimeZone) is { } start)
        {
            query = query.Where(sale => sale.SoldAtUtc >= start);
        }

        if (filter.Period.GetEndUtc(clock.LocalTimeZone) is { } end)
        {
            query = query.Where(sale => sale.SoldAtUtc < end);
        }

        return query;
    }
}
