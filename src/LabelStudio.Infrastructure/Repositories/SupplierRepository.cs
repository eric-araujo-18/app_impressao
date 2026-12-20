using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Persistence;
using LabelStudio.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="ISupplierRepository"/>
public sealed class SupplierRepository(IDbContextFactory<LabelStudioDbContext> contexts) : ISupplierRepository
{
    public async Task<PagedResult<SupplierSummary>> SearchAsync(
        SupplierFilter filter, PageRequest page, DateOnly today, TimeZoneInfo zone, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var query = context.Suppliers.AsNoTracking().MatchingText(filter.Text);
        if (filter.IsActive is { } isActive)
        {
            query = query.Where(supplier => supplier.IsActive == isActive);
        }

        var start = filter.PurchasedIn.GetStartUtc(zone);
        var end = filter.PurchasedIn.GetEndUtc(zone);
        if (start is not null || end is not null)
        {
            query = query.Where(supplier => context.StockMovements.Any(movement => movement.SupplierId == supplier.Id
                && movement.Kind == StockMovementKind.Purchase
                && (start == null || movement.OccurredAtUtc >= start)
                && (end == null || movement.OccurredAtUtc < end)));
        }

        var rows = await query
            .OrderBy(supplier => EF.Property<string>(supplier, SupplierTable.NameKey))
            .ThenBy(supplier => supplier.Id)
            .Skip(page.Skip)
            .Take(page.Size)
            .Select(supplier => new
            {
                Supplier = supplier,
                Products = context.ProductFamilies.Count(family => family.SupplierId == supplier.Id),
                LastPurchase = context.StockMovements
                    .Where(movement => movement.SupplierId == supplier.Id && movement.Kind == StockMovementKind.Purchase)
                    .OrderByDescending(movement => movement.OccurredAtUtc)
                    .Select(movement => (DateTime?)movement.OccurredAtUtc)
                    .FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        var ids = rows.Select(row => row.Supplier.Id).ToList();
        var open = (await context.Payables
                .AsNoTracking()
                .Where(payable => payable.SupplierId != null && ids.Contains(payable.SupplierId.Value) && payable.CancelledAtUtc == null && payable.Paid < payable.Amount)
                .ToListAsync(cancellationToken))
            .ToLookup(payable => payable.SupplierId!.Value);
        var items = rows
            .Select(row => new SupplierSummary(
                row.Supplier,
                row.Products,
                row.LastPurchase,
                open[row.Supplier.Id].Sum(payable => payable.Open),
                open[row.Supplier.Id].Where(payable => payable.DueOn < today).Sum(payable => payable.Open)))
            .ToList();
        return new PagedResult<SupplierSummary>(items, await query.CountAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<Supplier>> GetActiveAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.Suppliers
            .AsNoTracking()
            .Where(supplier => supplier.IsActive)
            .OrderBy(supplier => EF.Property<string>(supplier, SupplierTable.NameKey))
            .ToListAsync(cancellationToken);
    }

    public async Task<Supplier?> FindAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.Suppliers.AsNoTracking().FirstOrDefaultAsync(supplier => supplier.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<ValidationIssue>> SaveAsync(Supplier supplier, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(supplier);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var previousName = supplier.Id == 0
            ? null
            : await context.Suppliers.Where(stored => stored.Id == supplier.Id).Select(stored => stored.Name).FirstOrDefaultAsync(cancellationToken);
        if (supplier.Id != 0 && previousName is null)
        {
            return [ValidationIssue.Error("supplier.missing", "Este fornecedor não existe mais.")];
        }

        var key = SearchText.Normalize(supplier.Name);
        if (await context.Suppliers.AsNoTracking().FirstOrDefaultAsync(
                other => other.Id != supplier.Id && EF.Property<string>(other, SupplierTable.NameKey) == key, cancellationToken) is { } namesake)
        {
            return [ValidationIssue.Error("supplier.name.duplicate", $"Já existe um fornecedor chamado {namesake.Name}.")];
        }

        if (supplier.Document.Length > 0
            && await context.Suppliers.AsNoTracking().FirstOrDefaultAsync(
                other => other.Id != supplier.Id && other.Document == supplier.Document, cancellationToken) is { } owner)
        {
            var document = supplier.Document.Length == TaxDocument.CpfLength ? "CPF" : "CNPJ";
            return [ValidationIssue.Error("supplier.document.duplicate", $"Este {document} já está no cadastro de {owner.Name}.")];
        }

        context.Update(supplier);
        SupplierLinks.SetKeys(context, supplier);
        await context.SaveChangesAsync(cancellationToken);
        if (previousName is not null && previousName != supplier.Name)
        {
            // Os produtos mostram o nome do fornecedor: ao mudar no cadastro, muda neles também.
            await context.ProductFamilies
                .Where(family => family.SupplierId == supplier.Id)
                .ExecuteUpdateAsync(update => update.SetProperty(family => family.Supplier, supplier.Name), cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        context.ChangeTracker.Clear();
        return [];
    }

    public async Task<bool> RemoveAsync(int id, DateTime now, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var isUsed = await context.ProductFamilies.AnyAsync(family => family.SupplierId == id, cancellationToken)
            || await context.StockMovements.AnyAsync(movement => movement.SupplierId == id, cancellationToken)
            || await context.Payables.AnyAsync(payable => payable.SupplierId == id, cancellationToken);
        if (isUsed)
        {
            await context.Suppliers
                .Where(supplier => supplier.Id == id)
                .ExecuteUpdateAsync(update => update.SetProperty(supplier => supplier.IsActive, false).SetProperty(supplier => supplier.UpdatedAtUtc, now), cancellationToken);
        }
        else
        {
            await context.Suppliers.Where(supplier => supplier.Id == id).ExecuteDeleteAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return !isUsed;
    }

    public async Task<int> LinkProductsAsync(DateTime now, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        if (!await context.ProductFamilies.AnyAsync(family => family.SupplierId == null && family.Supplier != string.Empty, cancellationToken))
        {
            return 0;
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var count = await SupplierLinks.LinkProductsAsync(context, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return count;
    }

    public async Task<IReadOnlyList<Product>> GetProductsAsync(int supplierId, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.Products
            .AsNoTracking()
            .Include(product => product.Family)
            .Where(product => product.Family!.SupplierId == supplierId)
            .OrderBy(product => product.Family!.Name)
            .ThenBy(product => product.Id)
            .ToListAsync(cancellationToken);
    }
}
