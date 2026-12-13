using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.UnitTests.Support;

/// <summary>Documentos de exemplo usados por vários testes.</summary>
internal static class Documents
{
    public static LabelElement Text(ElementKind kind, RectMm bounds, double fontSize = 8, TextAlignment alignment = TextAlignment.Left) => new()
    {
        Kind = kind,
        Bounds = bounds,
        FontSizePt = fontSize,
        Alignment = alignment,
    };

    public static LabelElement Barcode(RectMm bounds, BarcodeSymbology symbology = BarcodeSymbology.Code128, bool showText = true) => new()
    {
        Kind = ElementKind.Barcode,
        Bounds = bounds,
        Symbology = symbology,
        ShowBarcodeText = showText,
        Alignment = TextAlignment.Center,
        FontSizePt = 7,
    };

    /// <summary>Etiqueta de 50 × 30 mm com nome, preço e código de barras.</summary>
    public static LabelDocument Simple(CompositionSettings? composition = null, params LabelContent[] contents) => new()
    {
        Name = "Etiqueta simples",
        LabelSize = new SizeMm(50, 30),
        Composition = composition ?? CompositionSettings.Default,
        Elements =
        [
            Text(ElementKind.ProductName, new RectMm(2, 2, 46, 5), 9),
            Text(ElementKind.Price, new RectMm(2, 8, 46, 8), 16, TextAlignment.Center),
            Barcode(new RectMm(2, 17, 46, 11)),
        ],
        Contents = contents.Length > 0 ? contents : [Shirt],
    };

    public static LabelContent Shirt { get; } = new()
    {
        ProductName = "Camiseta básica",
        ProductCode = "CAM-001",
        Price = 59.9m,
        Size = "M",
        Color = "Azul",
        Barcode = "CAM001",
    };

    public static LabelContent Pants { get; } = new()
    {
        ProductName = "Calça jeans",
        ProductCode = "CAL-002",
        Price = 129m,
        Size = "42",
        Color = "Preta",
        Barcode = "CAL002",
    };

    public static LabelContent Shoes { get; } = new()
    {
        ProductName = "Tênis casual",
        ProductCode = "TEN-003",
        Price = 249.5m,
        Size = "39",
        Color = "Branco",
        Barcode = "TEN003",
    };
}
