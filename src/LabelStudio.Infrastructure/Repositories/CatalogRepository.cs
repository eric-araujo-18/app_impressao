using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="ICatalogRepository"/>
public sealed class CatalogRepository(IDbContextFactory<LabelStudioDbContext> contexts) : ICatalogRepository
{
    public async Task<PagedResult<ProductFamily>> SearchAsync(
        CatalogFilter filter, PageRequest page, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var query = context.ProductFamilies.AsNoTracking().Matching(filter);
        var items = await WithDetails(query)
            .OrderBy(family => EF.Property<string>(family, LabelStudioDbContext.SearchTextColumn))
            .ThenBy(family => family.Id)
            .Skip(page.Skip)
            .Take(page.Size)
            .ToListAsync(cancellationToken);
        return new PagedResult<ProductFamily>(items, await query.CountAsync(cancellationToken));
    }

    public async Task<PagedResult<Product>> SearchVariationsAsync(
        CatalogFilter filter, PageRequest page, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(page);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var query = context.Products.AsNoTracking().Matching(filter);
        var items = await WithDetails(query)
            .OrderBy(product => EF.Property<string>(product, LabelStudioDbContext.SearchTextColumn))
            .ThenBy(product => product.Id)
            .Skip(page.Skip)
            .Take(page.Size)
            .ToListAsync(cancellationToken);
        return new PagedResult<Product>(items, await query.CountAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<Product>> GetVariationsAsync(
        IReadOnlyCollection<int> productIds, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var products = await WithDetails(context.Products.AsNoTracking())
            .Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);

        // A ordem pedida é mantida: ela define a posição de cada produto na composição.
        return [.. productIds.Where(products.ContainsKey).Select(id => products[id])];
    }

    public async Task<ProductFamily?> FindAsync(int familyId, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await WithDetails(context.ProductFamilies.AsNoTracking())
            .FirstOrDefaultAsync(family => family.Id == familyId, cancellationToken);
    }

    public async Task<ProductFamily?> FindByVariationAsync(int productId, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await WithDetails(context.ProductFamilies.AsNoTracking())
            .FirstOrDefaultAsync(family => family.Variations.Any(variation => variation.Id == productId), cancellationToken);
    }

    public async Task<Product?> FindByCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        var text = (code ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return null;
        }

        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await WithDetails(context.Products.AsNoTracking())
            .Where(product => product.Barcode == text || product.Code == text)
            .OrderByDescending(product => product.Barcode == text)
            .ThenByDescending(product => product.IsActive && product.Family!.IsActive)
            .ThenBy(product => product.HasRepeatedCodes)
            .ThenBy(product => product.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<CatalogSaveResult> SaveAsync(CatalogSave save, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(save);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var result = await new CatalogWriter(context).WriteAsync(save, cancellationToken);
        if (result.Issues.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return result;
    }

    public async Task SetActiveAsync(
        IReadOnlyCollection<int> familyIds, bool isActive, DateTime now, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await MarkAsync(context.ProductFamilies.Where(family => familyIds.Contains(family.Id)), isActive, now, cancellationToken);
    }

    public async Task<CatalogRemoval> RemoveAsync(
        IReadOnlyCollection<int> familyIds, DateTime now, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var variations = await context.Products
            .Where(product => familyIds.Contains(product.FamilyId))
            .Select(product => new { product.Id, product.FamilyId })
            .ToListAsync(cancellationToken);
        var withHistory = await CatalogHistory.FindAsync(context, [.. variations.Select(variation => variation.Id)], cancellationToken);
        var kept = variations.Where(variation => withHistory.Contains(variation.Id)).Select(variation => variation.FamilyId).ToHashSet();
        var deleted = familyIds.Where(id => !kept.Contains(id)).ToList();
        await MarkAsync(context.ProductFamilies.Where(family => kept.Contains(family.Id)), isActive: false, now, cancellationToken);
        var deletedCount = await DeleteFamiliesAsync(context, deleted, cancellationToken);
        await CatalogWriter.ClearSolvedRepetitionsAsync(context, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new CatalogRemoval(deletedCount, kept.Count);
    }

    public async Task<CatalogRemoval> RemoveVariationsAsync(
        IReadOnlyCollection<int> productIds, DateTime now, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var familyIds = await context.Products
            .Where(product => productIds.Contains(product.Id))
            .Select(product => product.FamilyId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var kept = await CatalogHistory.FindAsync(context, productIds, cancellationToken);
        var deleted = await context.Products
            .Where(product => productIds.Contains(product.Id) && !kept.Contains(product.Id))
            .ExecuteDeleteAsync(cancellationToken);
        await context.Products
            .Where(product => kept.Contains(product.Id))
            .ExecuteUpdateAsync(
                update => update.SetProperty(product => product.IsActive, false).SetProperty(product => product.UpdatedAtUtc, now),
                cancellationToken);

        // Sem nenhuma variação à venda, é o produto que fica desativado: reativá-lo traz de volta as que ele tinha.
        var exhausted = await context.ProductFamilies
            .Where(family => familyIds.Contains(family.Id) && !family.Variations.Any(variation => variation.IsActive))
            .Select(family => family.Id)
            .ToListAsync(cancellationToken);
        await context.Products
            .Where(product => kept.Contains(product.Id) && exhausted.Contains(product.FamilyId))
            .ExecuteUpdateAsync(update => update.SetProperty(product => product.IsActive, true), cancellationToken);
        var empty = await context.ProductFamilies
            .Where(family => exhausted.Contains(family.Id) && !family.Variations.Any())
            .Select(family => family.Id)
            .ToListAsync(cancellationToken);
        await DeleteFamiliesAsync(context, empty, cancellationToken);
        await MarkAsync(context.ProductFamilies.Where(family => exhausted.Contains(family.Id)), isActive: false, now, cancellationToken);
        await context.ProductFamilies
            .Where(family => familyIds.Contains(family.Id) && !exhausted.Contains(family.Id))
            .ExecuteUpdateAsync(
                update => update.SetProperty(family => family.UpdatedAtUtc, now).SetProperty(family => family.Version, family => family.Version + 1),
                cancellationToken);
        await CatalogWriter.ClearSolvedRepetitionsAsync(context, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new CatalogRemoval(deleted, kept.Count);
    }

    public async Task<int> GenerateMissingCodesAsync(DateTime now, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var families = await WithDetails(context.ProductFamilies.AsNoTracking())
            .Matching(new CatalogFilter { NeedsCodes = true })
            .OrderBy(family => family.Id)
            .ToListAsync(cancellationToken);
        var writer = new CatalogWriter(context);
        var changed = 0;
        foreach (var family in families)
        {
            foreach (var variation in family.Variations)
            {
                if (variation.HasRepeatedCodes)
                {
                    await ClearRepeatedAsync(context, family, variation, cancellationToken);
                }

                changed += variation.Code.Length == 0 || variation.Barcode.Length == 0 ? 1 : 0;
            }

            var result = await writer.WriteAsync(new CatalogSave(family) { SavedAtUtc = now }, cancellationToken);
            if (result.Issues.Count > 0)
            {
                throw new DataStoreException($"Não foi possível numerar \"{family.Name}\": {result.Issues[0].Message}");
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return changed;
    }

    public async Task<int> CountMissingCodesAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.Products.Matching(new CatalogFilter { NeedsCodes = true }).CountAsync(cancellationToken);
    }

    public async Task<int> CountAvailableAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.Products.Matching(new CatalogFilter { IsActive = true }).CountAsync(cancellationToken);
    }

    public async Task<CatalogSuggestions> GetSuggestionsAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return new CatalogSuggestions(
            await GetDistinctAsync(context.ProductFamilies.Select(family => family.Brand)),
            await GetDistinctAsync(context.ProductFamilies.Select(family => family.Manufacturer)),
            // Os fornecedores vêm do cadastro deles, que inclui os escritos nos produtos.
            await GetDistinctAsync(context.Suppliers.Where(supplier => supplier.IsActive).Select(supplier => supplier.Name)),
            await GetDistinctAsync(context.Products.Select(product => product.Size)),
            await GetDistinctAsync(context.Products.Select(product => product.Color)),
            await GetDistinctAsync(context.ProductFamilies.Select(family => family.Location)));

        async Task<IReadOnlyList<string>> GetDistinctAsync(IQueryable<string> values)
        {
            const int Limit = 500;
            var found = await values.Where(value => value != string.Empty).Distinct().Take(Limit).ToListAsync(cancellationToken);
            return [.. found.DistinctBy(value => SearchText.Normalize(value)).Order(StringComparer.CurrentCultureIgnoreCase)];
        }
    }

    public async Task<byte[]?> GetPictureAsync(int pictureId, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.Pictures
            .Where(picture => picture.Id == pictureId)
            .Select(picture => picture.Content)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private static IQueryable<ProductFamily> WithDetails(IQueryable<ProductFamily> families) => families
        .Include(family => family.Variations.OrderBy(variation => variation.Id))
        .Include(family => family.Category).ThenInclude(category => category!.Parent);

    private static IQueryable<Product> WithDetails(IQueryable<Product> products) => products
        .Include(product => product.Family).ThenInclude(family => family!.Category).ThenInclude(category => category!.Parent);

    private static Task<int> MarkAsync(
        IQueryable<ProductFamily> families, bool isActive, DateTime now, CancellationToken cancellationToken) =>
        families.ExecuteUpdateAsync(
            update => update
                .SetProperty(family => family.IsActive, isActive)
                .SetProperty(family => family.UpdatedAtUtc, now)
                .SetProperty(family => family.Version, family => family.Version + 1),
            cancellationToken);

    private static async Task<int> DeleteFamiliesAsync(LabelStudioDbContext context, List<int> ids, CancellationToken cancellationToken)
    {
        var pictures = await context.ProductFamilies
            .Where(family => ids.Contains(family.Id) && family.PictureId != null)
            .Select(family => family.PictureId!.Value)
            .ToListAsync(cancellationToken);
        var count = await context.ProductFamilies.Where(family => ids.Contains(family.Id)).ExecuteDeleteAsync(cancellationToken);
        await context.Pictures.Where(picture => pictures.Contains(picture.Id)).ExecuteDeleteAsync(cancellationToken);
        return count;
    }

    /// <summary>Esvazia só o que já pertence a outro produto: entre os que repetem um código, o mais antigo fica com ele.</summary>
    private static async Task ClearRepeatedAsync(
        LabelStudioDbContext context, ProductFamily family, Product variation, CancellationToken cancellationToken)
    {
        var owners = context.Products.Where(other => other.Id < variation.Id || (other.Id != variation.Id && !other.HasRepeatedCodes));
        if (await owners.AnyAsync(other => other.Code == variation.Code, cancellationToken))
        {
            family.Code = family.Code == variation.Code ? string.Empty : family.Code;
            variation.Code = string.Empty;
        }

        if (await owners.AnyAsync(other => other.Barcode == variation.Barcode, cancellationToken))
        {
            variation.Barcode = string.Empty;
        }
    }
}
