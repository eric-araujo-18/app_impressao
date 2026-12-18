using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>
/// Produtos como o LabelStudio os vê: uma lista simples em que cada linha é o que vai em uma etiqueta. É o mesmo cadastro do StockManager,
/// com as mesmas regras; custo, estoque e os demais dados que não aparecem aqui são preservados.
/// </summary>
public interface IProductService
{
    /// <summary>Disparado quando produtos são incluídos, alterados ou excluídos, aqui ou no StockManager.</summary>
    event EventHandler? Changed;

    /// <summary>Produtos ativos que contêm o texto; vazio lista todos, em ordem alfabética.</summary>
    Task<IReadOnlyList<Product>> SearchAsync(string? text, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Product>> GetByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    Task<OperationResult<Product>> SaveAsync(Product product, CancellationToken cancellationToken = default);

    /// <summary>Cria uma cópia já gravada, com o nome identificado como cópia e sem os códigos, que são exclusivos.</summary>
    Task<OperationResult<Product>> DuplicateAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Exclui os produtos sem histórico e desativa os que aparecem em vendas ou movimentações de estoque.</summary>
    Task<CatalogRemoval> DeleteAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IProductService"/>
public sealed class ProductService(ICatalogRepository catalog, StoreEvents events, AccessControl access, TimeProvider clock) : IProductService
{
    public event EventHandler? Changed
    {
        add => events.Changed += value;
        remove => events.Changed -= value;
    }

    public async Task<IReadOnlyList<Product>> SearchAsync(string? text, CancellationToken cancellationToken = default) =>
        (await catalog.SearchVariationsAsync(new CatalogFilter { Text = text, IsActive = true }, PageRequest.All, cancellationToken)).Items;

    public Task<IReadOnlyList<Product>> GetByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default) =>
        catalog.GetVariationsAsync(ids, cancellationToken);

    public async Task<OperationResult<Product>> SaveAsync(Product product, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(product);
        if (await access.DemandAsync(AccessRight.EditProducts, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<Product>(denied.Issues);
        }

        ProductFamily? family;
        if (product.Id == 0)
        {
            family = ProductFamily.FromLabelData(product);
        }
        else
        {
            family = await catalog.FindByVariationAsync(product.Id, cancellationToken);
            if (family is null)
            {
                return Operation.Failure<Product>("product.missing", "Este produto não existe mais.");
            }

            if (family.Variations.Single(variation => variation.Id == product.Id).UpdatedAtUtc != product.UpdatedAtUtc)
            {
                return Operation.Failure<Product>(
                    "product.changed", "Este produto foi alterado em outro lugar. Feche e abra de novo para ver os dados atuais.");
            }

            family.ReceiveLabelData(product);
        }

        family.Normalize();
        family.ApplyToVariations();
        var issues = ProductFamilyValidator.Validate(family);
        if (issues.HasErrors())
        {
            return Operation.Failure<Product>(issues);
        }

        // Aqui o cadastro é opcional e os códigos podem ficar em branco; é o StockManager que numera tudo.
        var saved = await catalog.SaveAsync(
            new CatalogSave(family)
            {
                GeneratesCodes = false,
                GeneratesBarcodes = false,
                SavedAtUtc = clock.GetUtcNow().UtcDateTime,
                SavedBy = access.RecordName(StockMovement.UserMaxLength),
            },
            cancellationToken);
        if (saved.Issues.HasErrors())
        {
            return Operation.Failure<Product>(saved.Issues);
        }

        events.NotifyChanged();
        var current = await catalog.FindAsync(saved.FamilyId, cancellationToken);
        return current?.Variations.FirstOrDefault(variation => product.Id == 0 || variation.Id == product.Id) is { } variation
            ? Operation.Success(variation)
            : Operation.Failure<Product>("product.missing", "Este produto não existe mais.");
    }

    public async Task<OperationResult<Product>> DuplicateAsync(int id, CancellationToken cancellationToken = default)
    {
        if (await catalog.GetVariationsAsync([id], cancellationToken) is not [var original])
        {
            return Operation.Failure<Product>("product.missing", "Este produto não existe mais.");
        }

        var copy = original.Clone();
        copy.Id = 0;
        copy.PublicId = Guid.NewGuid();
        copy.Name = CopyName.Create(original.Name, Product.NameMaxLength);
        copy.Code = string.Empty;
        copy.Barcode = string.Empty;
        return await SaveAsync(copy, cancellationToken);
    }

    public async Task<CatalogRemoval> DeleteAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(AccessRight.RemoveProducts, cancellationToken);
        var removal = await catalog.RemoveVariationsAsync(ids, clock.GetUtcNow().UtcDateTime, cancellationToken);
        events.NotifyChanged();
        return removal;
    }
}
