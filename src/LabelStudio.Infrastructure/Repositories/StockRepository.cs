using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="IStockRepository"/>
public sealed class StockRepository(IDbContextFactory<LabelStudioDbContext> contexts, TimeProvider clock) : IStockRepository
{
    public async Task<PagedResult<StockMovement>> GetMovementsAsync(
        MovementFilter filter, PageRequest page, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var query = Filter(context, filter);
        var items = await query
            .Include(movement => movement.Product).ThenInclude(product => product!.Family)
            .Include(movement => movement.Sale)
            .OrderByDescending(movement => movement.OccurredAtUtc)
            .ThenByDescending(movement => movement.Id)
            .Skip(page.Skip)
            .Take(page.Size)
            .ToListAsync(cancellationToken);
        var supplierIds = items.Where(movement => movement.SupplierId is not null).Select(movement => movement.SupplierId!.Value).Distinct().ToList();
        if (supplierIds.Count > 0)
        {
            var suppliers = await context.Suppliers.AsNoTracking().Where(supplier => supplierIds.Contains(supplier.Id)).ToDictionaryAsync(supplier => supplier.Id, cancellationToken);
            items.ForEach(movement => movement.Supplier = movement.SupplierId is { } id ? suppliers.GetValueOrDefault(id) : null);
        }

        return new PagedResult<StockMovement>(items, await query.CountAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<ValidationIssue>> RegisterAsync(
        IReadOnlyCollection<StockMovement> movements, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(movements);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var opening = movements.Where(movement => movement.Kind == StockMovementKind.InitialStock).Select(movement => movement.ProductId).ToList();
        if (opening.Count > 0 && await context.StockMovements.AnyAsync(movement => opening.Contains(movement.ProductId), cancellationToken))
        {
            return [ValidationIssue.Error("stock.initial.repeated", "Este produto já tem movimentações: lance uma entrada ou faça um ajuste.")];
        }

        return await CommitAsync(context, transaction, movements, allowsNegative: false, cancellationToken);
    }

    public async Task<IReadOnlyList<ValidationIssue>> AdjustAsync(StockMovement movement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(movement);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var current = await context.Products
            .Where(product => product.Id == movement.ProductId)
            .Select(product => (decimal?)product.Stock)
            .FirstOrDefaultAsync(cancellationToken);
        if (current is null)
        {
            return [ValidationIssue.Error("stock.missing", "Este produto não existe mais.")];
        }

        movement.Quantity = movement.Balance - current.Value;
        return movement.Quantity == 0
            ? [ValidationIssue.Error("stock.adjustment.same", $"O saldo já é {BrazilianFormat.Quantity(current.Value)}: não há o que ajustar.")]
            : await CommitAsync(context, transaction, [movement], allowsNegative: true, cancellationToken);
    }

    private static async Task<IReadOnlyList<ValidationIssue>> CommitAsync(
        LabelStudioDbContext context,
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction,
        IReadOnlyCollection<StockMovement> movements,
        bool allowsNegative,
        CancellationToken cancellationToken)
    {
        var issues = await StockLedger.ApplyAsync(context, movements, allowsNegative, cancellationToken);
        if (issues.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return issues;
    }

    private IQueryable<StockMovement> Filter(LabelStudioDbContext context, MovementFilter filter)
    {
        var query = context.StockMovements.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(filter.Text))
        {
            var products = context.Products.MatchingText(filter.Text).Select(product => product.Id);
            query = query.Where(movement => products.Contains(movement.ProductId));
        }

        if (filter.ProductId is { } product)
        {
            query = query.Where(movement => movement.ProductId == product);
        }

        if (filter.FamilyId is { } family)
        {
            query = query.Where(movement => movement.Product!.FamilyId == family);
        }

        if (filter.Kind is { } kind)
        {
            query = query.Where(movement => movement.Kind == kind);
        }

        if (filter.SupplierId is { } supplier)
        {
            query = query.Where(movement => movement.SupplierId == supplier);
        }

        if (filter.Period.GetStartUtc(clock.LocalTimeZone) is { } start)
        {
            query = query.Where(movement => movement.OccurredAtUtc >= start);
        }

        if (filter.Period.GetEndUtc(clock.LocalTimeZone) is { } end)
        {
            query = query.Where(movement => movement.OccurredAtUtc < end);
        }

        return query;
    }
}
