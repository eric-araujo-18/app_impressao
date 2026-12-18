using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.Controls;

namespace StockManager.Desktop.ViewModels;

/// <summary>Produto como aparece na lista, com as colunas da planilha de estoque da loja.</summary>
public sealed class ProductRow
{
    public ProductRow(ProductFamily family, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(family);
        Family = family;
        var active = family.Variations.Where(variation => variation.IsActive).ToList();
        Variations = family.HasGrid ? $"{active.Count:N0}" : string.Empty;
        Barcode = family.HasGrid
            ? (active.Count == 1 ? "1 variação" : $"{active.Count:N0} variações")
            : family.Variations.FirstOrDefault() is { } only ? (only.Barcode.Length > 0 ? only.Barcode : only.Code) : string.Empty;
        Price = DescribePrice([.. active.Select(variation => family.GetPrice(variation, today)).OfType<decimal>()]);
        Stock = BrazilianFormat.Quantity(family.Stock);
        Cost = BrazilianFormat.Money(family.Cost);
        Wholesale = BrazilianFormat.Money(family.WholesalePrice);
        (Status, Tone) = Describe(family, active);
        IsOnSale = active.Any(variation => variation.PromotionalPrice is not null) && family.IsPromotionActive(today);
    }

    public ProductFamily Family { get; }

    public string Name => Family.Name;

    public string Code => Family.Code;

    public string Brand => Family.Brand;

    public string Supplier => Family.Supplier;

    /// <summary>Código de barras do produto; nos que têm tamanhos e cores, quantas variações, cada uma com o seu código.</summary>
    public string Barcode { get; }

    /// <summary>Unidade de medida abreviada, como "un." ou "m".</summary>
    public string Unit => Family.Unit.ToAbbreviation();

    /// <summary>Preço de compra.</summary>
    public string Cost { get; }

    /// <summary>Preço de atacado; traço quando o produto não tem.</summary>
    public string Wholesale { get; }

    public string Category => Family.Category?.FullName ?? string.Empty;

    /// <summary>Quantidade de variações; vazio quando o produto não tem tamanhos nem cores.</summary>
    public string Variations { get; }

    /// <summary>Preço que vale hoje, ou o menor e o maior entre as variações.</summary>
    public string Price { get; }

    public bool IsOnSale { get; }

    public string Stock { get; }

    public string Status { get; }

    public BadgeTone Tone { get; }

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => Name;

    private static string DescribePrice(List<decimal> prices) => prices.Count == 0
        ? "—"
        : prices.Min() == prices.Max()
            ? BrazilianFormat.Money(prices[0])
            : $"{BrazilianFormat.Money(prices.Min())} a {BrazilianFormat.Money(prices.Max())}";

    private static (string Status, BadgeTone Tone) Describe(ProductFamily family, List<Product> active)
    {
        if (!family.IsActive)
        {
            return ("Desativado", BadgeTone.Neutral);
        }

        var levels = active.Select(variation => ProductFamily.GetStockLevel(variation.Stock, variation.MinimumStock)).ToList();
        if (levels.TrueForAll(level => level == StockLevel.Out))
        {
            return ("Sem estoque", BadgeTone.Danger);
        }

        var missing = levels.Count(level => level == StockLevel.Out);
        if (missing > 0)
        {
            return (missing == 1 ? "Falta 1 variação" : $"Faltam {missing} variações", BadgeTone.Warning);
        }

        return levels.Contains(StockLevel.Low) ? ("Estoque baixo", BadgeTone.Warning) : ("Disponível", BadgeTone.Success);
    }
}
