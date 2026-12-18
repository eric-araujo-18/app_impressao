using LabelStudio.Domain.Entities;

namespace LabelStudio.Domain.ValueObjects;

/// <summary>Informações apresentadas em uma etiqueta. Todos os campos são opcionais.</summary>
public sealed record LabelContent
{
    public static LabelContent Empty { get; } = new();

    /// <summary>Produto de origem, quando o conteúdo veio do cadastro.</summary>
    public int? ProductId { get; init; }

    public string StoreName { get; init; } = string.Empty;

    public string ProductName { get; init; } = string.Empty;

    public string ProductCode { get; init; } = string.Empty;

    public decimal? Price { get; init; }

    /// <summary>Preço de atacado; nulo quando o produto não tem.</summary>
    public decimal? WholesalePrice { get; init; }

    public string Size { get; init; } = string.Empty;

    public string Color { get; init; } = string.Empty;

    public string Barcode { get; init; } = string.Empty;

    public string Brand { get; init; } = string.Empty;

    /// <summary>Verdadeiro quando nenhum dado do produto foi informado (o nome da loja não conta).</summary>
    public bool IsProductEmpty =>
        string.IsNullOrWhiteSpace(ProductName)
        && string.IsNullOrWhiteSpace(ProductCode)
        && Price is null
        && WholesalePrice is null
        && string.IsNullOrWhiteSpace(Size)
        && string.IsNullOrWhiteSpace(Color)
        && string.IsNullOrWhiteSpace(Barcode)
        && string.IsNullOrWhiteSpace(Brand);

    public static LabelContent FromProduct(Product product, string? storeName = null)
    {
        ArgumentNullException.ThrowIfNull(product);
        return new LabelContent
        {
            ProductId = product.Id == 0 ? null : product.Id,
            StoreName = storeName ?? string.Empty,
            ProductName = product.Name,
            ProductCode = product.Code,
            Price = product.Price,
            WholesalePrice = product.Family?.WholesalePrice,
            Size = product.Size,
            Color = product.Color,
            Barcode = product.Barcode,
            Brand = product.Brand,
        };
    }

    /// <summary>Descrição curta para listas e histórico, como "Camisa · M · Preta".</summary>
    public string Describe()
    {
        string[] parts = [ProductName, Size, Color];
        var description = string.Join(" · ", parts.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part.Trim()));
        if (description.Length > 0)
        {
            return description;
        }

        string[] fallbacks = [ProductCode, Barcode];
        return fallbacks.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim() ?? "Etiqueta sem dados de produto";
    }
}
