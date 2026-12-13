using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Domain.Presets;

/// <summary>Modelos de exemplo gravados na primeira execução. O usuário pode editá-los ou excluí-los livremente.</summary>
public static class DefaultTemplates
{
    public static IReadOnlyList<LabelTemplate> Create() =>
    [
        CreateClothing(),
        CreatePrice(),
        CreatePromotion(),
        CreateBarcodeOnly(),
        CreateIdentification(),
    ];

    private static LabelTemplate CreateClothing() => Build(
        "Etiqueta para roupas",
        "40 × 60 mm, duas colunas: loja, produto, tamanho em destaque, cor, preço e código de barras.",
        width: 40,
        height: 60,
        count: 2,
        [
            Text(ElementKind.StoreName, 2, 2, 36, 5, 10, bold: true, TextAlignment.Center),
            new LabelElement { Kind = ElementKind.Line, XMm = 4, YMm = 7.75, WidthMm = 32, HeightMm = 0.25 },
            Text(ElementKind.ProductName, 2, 9, 36, 9, 9, bold: false, TextAlignment.Center),
            Text(ElementKind.Size, 2, 19, 17, 8, 14, bold: true, TextAlignment.Center, highlight: ElementHighlight.Box),
            Text(ElementKind.Color, 20, 19, 18, 8, 9, bold: false, TextAlignment.Center),
            Text(ElementKind.Price, 2, 29, 36, 9, 18, bold: true, TextAlignment.Center, prefix: "R$ "),
            Barcode(2, 40, 36, 14),
            Text(ElementKind.ProductCode, 2, 54.5, 36, 3.5, 6, bold: false, TextAlignment.Center, prefix: "Cód.: "),
        ]);

    private static LabelTemplate CreatePrice() => Build(
        "Etiqueta de preço",
        "50 × 30 mm, duas colunas: produto, preço em destaque e código de barras.",
        width: 50,
        height: 30,
        count: 2,
        [
            Text(ElementKind.ProductName, 1.5, 1.5, 47, 7, 8, bold: true, TextAlignment.Center),
            Text(ElementKind.Price, 1.5, 8.5, 47, 9, 20, bold: true, TextAlignment.Center, prefix: "R$ "),
            Barcode(1.5, 18, 47, 10.5),
        ]);

    private static LabelTemplate CreatePromotion() => Build(
        "Etiqueta promocional",
        "100 × 50 mm: faixa de promoção, produto e preço grande.",
        width: 100,
        height: 50,
        count: 1,
        [
            StaticText("PROMOÇÃO", 2, 2, 96, 11, 24, ElementHighlight.Inverted),
            Text(ElementKind.ProductName, 2, 14.5, 96, 9, 14, bold: true, TextAlignment.Center),
            Text(ElementKind.Price, 2, 24, 96, 18, 44, bold: true, TextAlignment.Center, prefix: "R$ "),
            Text(ElementKind.StoreName, 2, 43.5, 55, 4.5, 8, bold: false, TextAlignment.Left),
            Text(ElementKind.ProductCode, 58, 43.5, 40, 4.5, 8, bold: false, TextAlignment.Right, prefix: "Cód.: "),
        ]);

    private static LabelTemplate CreateBarcodeOnly() => Build(
        "Código de barras",
        "33 × 22 mm, três colunas: nome do produto e código de barras.",
        width: 33,
        height: 22,
        count: 3,
        [
            Text(ElementKind.ProductName, 1.5, 1.5, 30, 5.5, 6.5, bold: false, TextAlignment.Center),
            Barcode(1, 7.5, 31, 13),
        ]);

    private static LabelTemplate CreateIdentification() => Build(
        "Identificação de produto",
        "60 × 40 mm: nome, código, tamanho, cor e código de barras para estoque.",
        width: 60,
        height: 40,
        count: 1,
        [
            new LabelElement { Kind = ElementKind.Frame, XMm = 1, YMm = 1, WidthMm = 58, HeightMm = 38, StrokeMm = 0.375 },
            Text(ElementKind.ProductName, 2.5, 2.5, 55, 8, 10, bold: true, TextAlignment.Left),
            Text(ElementKind.ProductCode, 2.5, 11, 55, 4.5, 9, bold: false, TextAlignment.Left, prefix: "Código: "),
            Text(ElementKind.Size, 2.5, 16, 27, 4.5, 9, bold: false, TextAlignment.Left, prefix: "Tam.: "),
            Text(ElementKind.Color, 30, 16, 27.5, 4.5, 9, bold: false, TextAlignment.Left, prefix: "Cor: "),
            Barcode(2.5, 21.5, 55, 16),
        ]);

    private static LabelTemplate Build(
        string name,
        string description,
        double width,
        double height,
        int count,
        List<LabelElement> elements)
    {
        for (var index = 0; index < elements.Count; index++)
        {
            elements[index].ZIndex = index;
        }

        return new LabelTemplate
        {
            Name = name,
            Description = description,
            LabelWidthMm = width,
            LabelHeightMm = height,
            MarginLeftMm = 1,
            MarginTopMm = 1,
            MarginRightMm = 1,
            MarginBottomMm = 1,
            LabelsPerComposition = count,
            Arrangement = LabelArrangement.SideBySide,
            SpacingMm = LabelSizePresets.ColumnSpacingMm,
            Elements = elements,
        };
    }

    private static LabelElement Text(
        ElementKind kind,
        double x,
        double y,
        double width,
        double height,
        double fontSize,
        bool bold,
        TextAlignment alignment,
        string prefix = "",
        ElementHighlight highlight = ElementHighlight.None) => new()
        {
            Kind = kind,
            XMm = x,
            YMm = y,
            WidthMm = width,
            HeightMm = height,
            FontSizePt = fontSize,
            IsBold = bold,
            Alignment = alignment,
            Prefix = prefix,
            Highlight = highlight,
        };

    private static LabelElement StaticText(
        string text,
        double x,
        double y,
        double width,
        double height,
        double fontSize,
        ElementHighlight highlight)
    {
        var element = Text(ElementKind.StaticText, x, y, width, height, fontSize, bold: true, TextAlignment.Center, highlight: highlight);
        element.Text = text;
        return element;
    }

    private static LabelElement Barcode(double x, double y, double width, double height) => new()
    {
        Kind = ElementKind.Barcode,
        XMm = x,
        YMm = y,
        WidthMm = width,
        HeightMm = height,
        FontSizePt = 7,
        Alignment = TextAlignment.Center,
        Symbology = BarcodeSymbology.Automatic,
    };
}
