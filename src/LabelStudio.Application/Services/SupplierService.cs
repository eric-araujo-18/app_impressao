using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>Fornecedores da loja, com os produtos, as entradas de mercadoria e as contas de cada um.</summary>
public interface ISupplierService
{
    Task<PagedResult<SupplierSummary>> SearchAsync(SupplierFilter filter, PageRequest page, CancellationToken cancellationToken = default);

    /// <summary>Os ativos, em ordem alfabética, para escolher em listas.</summary>
    Task<IReadOnlyList<Supplier>> GetActiveAsync(CancellationToken cancellationToken = default);

    Task<Supplier?> FindAsync(int id, CancellationToken cancellationToken = default);

    Task<OperationResult<Supplier>> SaveAsync(Supplier supplier, CancellationToken cancellationToken = default);

    /// <summary>Apaga o fornecedor; quem já tem produtos, compras ou contas é só desativado, para o histórico continuar completo.</summary>
    /// <returns>Verdadeiro quando o registro deixou de existir; falso quando foi desativado.</returns>
    Task<OperationResult<bool>> RemoveAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Ficha do fornecedor: produtos, entradas de mercadoria e contas do período.</summary>
    Task<SupplierFile?> GetFileAsync(int id, DateRange period, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="ISupplierService"/>
public sealed class SupplierService(
    ISupplierRepository suppliers,
    IStockRepository stock,
    IPayableRepository payables,
    StoreEvents events,
    AccessControl access,
    TimeProvider clock) : ISupplierService
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    public Task<PagedResult<SupplierSummary>> SearchAsync(SupplierFilter filter, PageRequest page, CancellationToken cancellationToken = default) =>
        suppliers.SearchAsync(filter, page, Today, clock.LocalTimeZone, cancellationToken);

    public Task<IReadOnlyList<Supplier>> GetActiveAsync(CancellationToken cancellationToken = default) => suppliers.GetActiveAsync(cancellationToken);

    public Task<Supplier?> FindAsync(int id, CancellationToken cancellationToken = default) => suppliers.FindAsync(id, cancellationToken);

    public async Task<OperationResult<Supplier>> SaveAsync(Supplier supplier, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(supplier);
        if (await access.DemandAsync(AccessRight.ManageSuppliers, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<Supplier>(denied.Issues);
        }

        var prepared = supplier.Clone();
        prepared.Normalize();
        var issues = SupplierValidator.Validate(prepared);
        if (!issues.HasErrors())
        {
            var now = clock.GetUtcNow().UtcDateTime;
            prepared.CreatedAtUtc = prepared.Id == 0 ? now : prepared.CreatedAtUtc;
            prepared.UpdatedAtUtc = now;
            issues = await suppliers.SaveAsync(prepared, cancellationToken);
        }

        if (issues.HasErrors())
        {
            return Operation.Failure<Supplier>(issues);
        }

        events.NotifyChanged();
        return Operation.Success(prepared);
    }

    public async Task<OperationResult<bool>> RemoveAsync(int id, CancellationToken cancellationToken = default)
    {
        if (await access.DemandAsync(AccessRight.ManageSuppliers, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<bool>(denied.Issues);
        }

        var isGone = await suppliers.RemoveAsync(id, clock.GetUtcNow().UtcDateTime, cancellationToken);
        events.NotifyChanged();
        return Operation.Success(isGone);
    }

    public async Task<SupplierFile?> GetFileAsync(int id, DateRange period, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(period);
        if (await suppliers.FindAsync(id, cancellationToken) is not { } supplier)
        {
            return null;
        }

        var products = await suppliers.GetProductsAsync(id, cancellationToken);
        var purchases = await stock.GetMovementsAsync(
            new MovementFilter { SupplierId = id, Kind = StockMovementKind.Purchase, Period = period }, PageRequest.All, cancellationToken);

        // Só quem cuida das contas a pagar vê as contas do fornecedor.
        if (await access.IsEnforcedAsync(cancellationToken) && !access.Has(AccessRight.ManagePayables))
        {
            return new SupplierFile(supplier, products, purchases.Items, []);
        }

        // As contas do período e, fora dele, as que ainda estão em aberto: a ficha nunca esconde uma dívida.
        var today = Today;
        var dated = await payables.SearchAsync(
            new PayableFilter { SupplierId = id, View = PayableView.All, Period = period }, today, clock.LocalTimeZone, cancellationToken);
        var open = await payables.SearchAsync(new PayableFilter { SupplierId = id, View = PayableView.Open }, today, clock.LocalTimeZone, cancellationToken);
        var bills = dated.Concat(open).DistinctBy(payable => payable.Id).OrderBy(payable => payable.DueOn).ThenBy(payable => payable.Id).ToList();
        return new SupplierFile(supplier, products, purchases.Items, bills);
    }
}
