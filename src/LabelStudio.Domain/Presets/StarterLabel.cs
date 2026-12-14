using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Presets;

/// <summary>Etiqueta apresentada quando o usuário começa sem escolher um modelo: produto, preço e código de barras.</summary>
public static class StarterLabel
{
    public static LabelDocument Create(SizeMm size, double marginMm, double spacingMm, string storeName, string fontFamily)
    {
        // Em etiquetas muito pequenas a margem padrão poderia ocupar a área inteira.
        var margin = Math.Min(marginMm, Math.Min(size.Width, size.Height) / 5);
        var margins = Margins.Uniform(margin);
        List<LabelElement> elements =
        [
            CreateField(ElementKind.ProductName, isBold: true, fontFamily),
            CreateField(ElementKind.Price, isBold: true, fontFamily),
            CreateField(ElementKind.Barcode, isBold: false, fontFamily),
        ];
        elements[1].Prefix = "R$ ";
        elements[2].FontSizePt = 7;
        for (var index = 0; index < elements.Count; index++)
        {
            elements[index].ZIndex = index;
        }

        return new LabelDocument
        {
            LabelSize = size,
            Margins = margins,
            Composition = CompositionSettings.Default with { SpacingMm = spacingMm },
            Elements = AutoArranger.Arrange(elements, size, margins),
            Contents = [LabelContent.Empty with { StoreName = storeName }],
        };
    }

    private static LabelElement CreateField(ElementKind kind, bool isBold, string fontFamily) => new()
    {
        Kind = kind,
        IsBold = isBold,
        FontFamily = fontFamily,
        Alignment = TextAlignment.Center,
    };
}
