using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>Entradas, saídas e ajustes de estoque. Nenhum saldo muda sem uma movimentação que o explique.</summary>
public interface IStockService
{
    Task<PagedResult<StockMovement>> GetMovementsAsync(MovementFilter filter, PageRequest page, CancellationToken cancellationToken = default);

    Task<OperationResult> RegisterAsync(StockEntry entry, CancellationToken cancellationToken = default);

    /// <summary>Acerta o saldo pela quantidade contada na prateleira.</summary>
    Task<OperationResult> AdjustAsync(
        int productId, decimal countedQuantity, string reason, string notes = "", CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IStockService"/>
public sealed class StockService(
    IStockRepository stock,
    ICatalogRepository catalog,
    StoreEvents events,
    AccessControl access,
    TimeProvider clock) : IStockService
{
    public Task<PagedResult<StockMovement>> GetMovementsAsync(
        MovementFilter filter, PageRequest page, CancellationToken cancellationToken = default) =>
        stock.GetMovementsAsync(filter, page, cancellationToken);

    public async Task<OperationResult> RegisterAsync(StockEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var permission = StockMovementValidator.IsExit(entry.Kind) ? AccessRight.StockAdjustments : AccessRight.StockEntries;
        if (await access.DemandAsync(permission, cancellationToken) is { Succeeded: false } denied)
        {
            return denied;
        }

        var movement = Create(entry.ProductId, entry.Kind, entry.Reason, entry.Notes);
        movement.Document = TextCleaner.Line(entry.Document);
        if (entry.Kind == StockMovementKind.Purchase)
        {
            // O fornecedor e o custo só valem para compras: guardam de quem e por quanto a mercadoria veio.
            movement.SupplierId = entry.SupplierId;
            movement.UnitCost = entry.UnitCost is { } cost ? Money.Round(cost) : null;
        }

        movement.Quantity = StockMovementValidator.IsExit(entry.Kind) ? -entry.Quantity : entry.Quantity;
        return await FinishAsync(
            movement,
            entry.Quantity,
            () => stock.RegisterAsync([movement], cancellationToken),
            cancellationToken);
    }

    public async Task<OperationResult> AdjustAsync(
        int productId, decimal countedQuantity, string reason, string notes = "", CancellationToken cancellationToken = default)
    {
        if (await access.DemandAsync(AccessRight.StockAdjustments, cancellationToken) is { Succeeded: false } denied)
        {
            return denied;
        }

        var movement = Create(productId, StockMovementKind.Adjustment, reason, notes);
        movement.Balance = countedQuantity;
        return await FinishAsync(movement, countedQuantity, () => stock.AdjustAsync(movement, cancellationToken), cancellationToken);
    }

    private StockMovement Create(int productId, StockMovementKind kind, string reason, string notes) => new()
    {
        ProductId = productId,
        Kind = kind,
        Origin = MovementOrigin.Manual,
        OccurredAtUtc = clock.GetUtcNow().UtcDateTime,
        Reason = TextCleaner.Line(reason),
        Notes = TextCleaner.Paragraph(notes),
        RegisteredBy = access.RecordName(StockMovement.UserMaxLength),
    };

    private async Task<OperationResult> FinishAsync(
        StockMovement movement, decimal quantity, Func<Task<IReadOnlyList<ValidationIssue>>> save, CancellationToken cancellationToken)
    {
        if (await catalog.GetVariationsAsync([movement.ProductId], cancellationToken) is not [var product])
        {
            return OperationResult.Failure("stock.missing", "Este produto não existe mais.");
        }

        var issues = StockMovementValidator.Validate(
            movement.Kind, quantity, product.Family?.Unit ?? MeasureUnit.Unit, movement.Reason, movement.Notes, movement.Document, movement.UnitCost);
        if (!issues.HasErrors())
        {
            issues = await save();
        }

        if (issues.HasErrors())
        {
            return OperationResult.Failure(issues);
        }

        events.NotifyChanged();
        return OperationResult.Success;
    }
}
