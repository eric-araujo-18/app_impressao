using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>Produtos com variações, custos, estoque mínimo e os demais dados da loja.</summary>
public interface ICatalogService
{
    Task<PagedResult<ProductFamily>> SearchAsync(CatalogFilter filter, PageRequest page, CancellationToken cancellationToken = default);

    Task<PagedResult<Product>> SearchVariationsAsync(CatalogFilter filter, PageRequest page, CancellationToken cancellationToken = default);

    Task<ProductFamily?> FindAsync(int familyId, CancellationToken cancellationToken = default);

    /// <summary>Variação com exatamente este código de barras ou código, como a que um leitor envia.</summary>
    Task<Product?> FindByCodeAsync(string code, CancellationToken cancellationToken = default);

    /// <param name="family">Produto com todas as variações que deve ter.</param>
    /// <param name="openingStock">Saldo inicial das variações novas, por <see cref="Product.PublicId"/>.</param>
    /// <param name="picture">Foto nova; vazia remove a atual e nula a mantém.</param>
    /// <param name="openingDocument">Número da nota fiscal da compra que trouxe o saldo inicial.</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    Task<OperationResult<ProductFamily>> SaveAsync(
        ProductFamily family,
        IReadOnlyDictionary<Guid, decimal>? openingStock = null,
        byte[]? picture = null,
        string openingDocument = "",
        CancellationToken cancellationToken = default);

    /// <summary>Cria uma cópia já gravada, com códigos novos e sem estoque.</summary>
    Task<OperationResult<ProductFamily>> DuplicateAsync(int familyId, CancellationToken cancellationToken = default);

    Task SetActiveAsync(IReadOnlyCollection<int> familyIds, bool isActive, CancellationToken cancellationToken = default);

    /// <summary>Apaga os produtos sem histórico e desativa os demais.</summary>
    Task<CatalogRemoval> DeleteAsync(IReadOnlyCollection<int> familyIds, CancellationToken cancellationToken = default);

    /// <summary>Variações com código repetido ou em branco, vindas do LabelStudio.</summary>
    Task<int> CountMissingCodesAsync(CancellationToken cancellationToken = default);

    Task<int> GenerateMissingCodesAsync(CancellationToken cancellationToken = default);

    Task<CatalogSuggestions> GetSuggestionsAsync(CancellationToken cancellationToken = default);

    Task<byte[]?> GetPictureAsync(int pictureId, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="ICatalogService"/>
public sealed class CatalogService(
    ICatalogRepository catalog, ISettingsService settings, StoreEvents events, AccessControl access, TimeProvider clock) : ICatalogService
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public Task<PagedResult<ProductFamily>> SearchAsync(CatalogFilter filter, PageRequest page, CancellationToken cancellationToken = default) =>
        catalog.SearchAsync(filter, page, cancellationToken);

    public Task<PagedResult<Product>> SearchVariationsAsync(
        CatalogFilter filter, PageRequest page, CancellationToken cancellationToken = default) =>
        catalog.SearchVariationsAsync(filter, page, cancellationToken);

    public Task<ProductFamily?> FindAsync(int familyId, CancellationToken cancellationToken = default) =>
        catalog.FindAsync(familyId, cancellationToken);

    public Task<Product?> FindByCodeAsync(string code, CancellationToken cancellationToken = default) =>
        catalog.FindByCodeAsync(code, cancellationToken);

    public async Task<OperationResult<ProductFamily>> SaveAsync(
        ProductFamily family,
        IReadOnlyDictionary<Guid, decimal>? openingStock = null,
        byte[]? picture = null,
        string openingDocument = "",
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(family);
        var document = TextCleaner.Line(openingDocument ?? string.Empty);
        if (await access.DemandAsync(AccessRight.EditProducts, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<ProductFamily>(denied.Issues);
        }

        var prepared = family.Clone();
        prepared.Normalize();
        prepared.ApplyToVariations();
        var opening = openingStock ?? new Dictionary<Guid, decimal>();
        List<ValidationIssue> issues =
        [
            .. ProductFamilyValidator.Validate(prepared),
            .. opening.Values
                .Where(quantity => quantity != 0)
                .SelectMany(quantity => StockMovementValidator.Validate(StockMovementKind.InitialStock, quantity, prepared.Unit, "Cadastro", string.Empty, document))
                .DistinctBy(issue => issue.Code),
        ];
        if (issues.HasErrors())
        {
            return Operation.Failure<ProductFamily>(issues);
        }

        var saved = await catalog.SaveAsync(
            new CatalogSave(prepared)
            {
                OpeningStock = opening,
                OpeningDocument = document,
                Picture = picture,
                GeneratesBarcodes = settings.Current.Store.GeneratesBarcodes,
                SavedAtUtc = Now,
                SavedBy = access.RecordName(StockMovement.UserMaxLength),
            },
            cancellationToken);
        if (saved.Issues.HasErrors())
        {
            return Operation.Failure<ProductFamily>(saved.Issues);
        }

        events.NotifyChanged();
        return await catalog.FindAsync(saved.FamilyId, cancellationToken) is { } current
            ? Operation.Success(current)
            : Missing();
    }

    public async Task<OperationResult<ProductFamily>> DuplicateAsync(int familyId, CancellationToken cancellationToken = default)
    {
        if (await catalog.FindAsync(familyId, cancellationToken) is not { } original)
        {
            return Missing();
        }

        var copy = original.Clone();
        copy.Id = 0;
        copy.PublicId = Guid.NewGuid();
        copy.Name = CopyName.Create(original.Name, Product.NameMaxLength);
        copy.Code = string.Empty;
        copy.IsActive = true;
        foreach (var variation in copy.Variations)
        {
            variation.Id = 0;
            variation.FamilyId = 0;
            variation.PublicId = Guid.NewGuid();
            variation.Code = string.Empty;
            variation.Barcode = string.Empty;
            variation.HasRepeatedCodes = false;
        }

        var picture = original.PictureId is { } id ? await catalog.GetPictureAsync(id, cancellationToken) : null;
        return await SaveAsync(copy, picture: picture, cancellationToken: cancellationToken);
    }

    public async Task SetActiveAsync(IReadOnlyCollection<int> familyIds, bool isActive, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(isActive ? AccessRight.EditProducts : AccessRight.RemoveProducts, cancellationToken);
        await catalog.SetActiveAsync(familyIds, isActive, Now, cancellationToken);
        events.NotifyChanged();
    }

    public async Task<CatalogRemoval> DeleteAsync(IReadOnlyCollection<int> familyIds, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(AccessRight.RemoveProducts, cancellationToken);
        var removal = await catalog.RemoveAsync(familyIds, Now, cancellationToken);
        events.NotifyChanged();
        return removal;
    }

    public Task<int> CountMissingCodesAsync(CancellationToken cancellationToken = default) => catalog.CountMissingCodesAsync(cancellationToken);

    public async Task<int> GenerateMissingCodesAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(AccessRight.EditProducts, cancellationToken);
        var changed = await catalog.GenerateMissingCodesAsync(Now, cancellationToken);
        events.NotifyChanged();
        return changed;
    }

    public Task<CatalogSuggestions> GetSuggestionsAsync(CancellationToken cancellationToken = default) =>
        catalog.GetSuggestionsAsync(cancellationToken);

    public Task<byte[]?> GetPictureAsync(int pictureId, CancellationToken cancellationToken = default) =>
        catalog.GetPictureAsync(pictureId, cancellationToken);

    private static OperationResult<ProductFamily> Missing() =>
        Operation.Failure<ProductFamily>("product.missing", "Este produto não existe mais.");
}
