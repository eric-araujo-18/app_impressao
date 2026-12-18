using LabelStudio.Application.DTOs;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Infrastructure.Persistence;

/// <summary>Filtros de produtos, iguais em todas as listas.</summary>
internal static class CatalogQueries
{
    public static IQueryable<ProductFamily> Matching(this IQueryable<ProductFamily> families, CatalogFilter filter)
    {
        var query = families.MatchingText(filter.Text);
        if (filter.WithoutCategory)
        {
            query = query.Where(family => family.CategoryId == null);
        }
        else if (filter.CategoryId is { } category)
        {
            query = query.Where(family => family.CategoryId == category || family.Category!.ParentId == category);
        }

        if (filter.Brand is { Length: > 0 } brand)
        {
            query = query.Where(family => family.Brand == brand);
        }

        if (filter.Supplier is { Length: > 0 } supplier)
        {
            query = query.Where(family => family.Supplier == supplier);
        }

        if (filter.IsActive is { } isActive)
        {
            query = query.Where(family => family.IsActive == isActive);
        }

        if (filter.NeedsCodes)
        {
            query = query.Where(family => family.Variations.Any(
                variation => variation.HasRepeatedCodes || variation.Code == string.Empty || variation.Barcode == string.Empty));
        }

        return filter.Level switch
        {
            StockLevel.Out => query.Where(family => family.Variations.Any(variation => variation.IsActive && variation.Stock <= 0)),
            StockLevel.Low => query.Where(family => family.Variations.Any(variation => variation.IsActive
                && variation.Stock > 0
                && variation.MinimumStock > 0
                && variation.Stock <= variation.MinimumStock)),
            StockLevel.Normal => query.Where(family => family.Variations.Any(variation => variation.IsActive
                && variation.Stock > 0
                && (variation.MinimumStock == 0 || variation.Stock > variation.MinimumStock))),
            _ => query,
        };
    }

    public static IQueryable<Product> Matching(this IQueryable<Product> products, CatalogFilter filter)
    {
        var query = products.MatchingText(filter.Text);
        if (filter.WithoutCategory)
        {
            query = query.Where(product => product.Family!.CategoryId == null);
        }
        else if (filter.CategoryId is { } category)
        {
            query = query.Where(product => product.Family!.CategoryId == category || product.Family.Category!.ParentId == category);
        }

        if (filter.Brand is { Length: > 0 } brand)
        {
            query = query.Where(product => product.Family!.Brand == brand);
        }

        if (filter.Supplier is { Length: > 0 } supplier)
        {
            query = query.Where(product => product.Family!.Supplier == supplier);
        }

        if (filter.IsActive is { } isActive)
        {
            query = query.Where(product => (product.IsActive && product.Family!.IsActive) == isActive);
        }

        if (filter.NeedsCodes)
        {
            query = query.Where(product => product.HasRepeatedCodes || product.Code == string.Empty || product.Barcode == string.Empty);
        }

        return filter.Level switch
        {
            StockLevel.Out => query.Where(product => product.Stock <= 0),
            StockLevel.Low => query.Where(product =>
                product.Stock > 0 && product.MinimumStock > 0 && product.Stock <= product.MinimumStock),
            StockLevel.Normal => query.Where(product =>
                product.Stock > 0 && (product.MinimumStock == 0 || product.Stock > product.MinimumStock)),
            _ => query,
        };
    }
}
