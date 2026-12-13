using LabelStudio.Application.Interfaces.Barcodes;
using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Scenes;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Rendering.Components;

namespace LabelStudio.Rendering.Layout;

/// <summary>Converte um elemento em itens posicionados, ainda no sentido de leitura da etiqueta.</summary>
internal sealed class ElementLayouter(TextComponent text, BarcodeComponent barcode, IBarcodeEncoder encoder, IFontCatalog fonts)
{
    public IReadOnlyList<SceneItem> Layout(
        LabelElement element,
        LabelContent content,
        int contentIndex,
        PrintResolution resolution,
        bool includePlaceholders,
        List<ValidationIssue> issues)
    {
        var bounds = ToDots(element.Bounds, resolution);
        if (element.Kind == ElementKind.Line)
        {
            return [new SceneFill { Bounds = bounds, ElementId = element.Id, ContentIndex = contentIndex }];
        }

        if (element.Kind == ElementKind.Frame)
        {
            return [CreateFrame(element, bounds, contentIndex, resolution)];
        }

        return element.Kind == ElementKind.Barcode
            ? LayoutBarcode(element, content, contentIndex, bounds, resolution, includePlaceholders, issues)
            : LayoutText(element, content, contentIndex, bounds, resolution, includePlaceholders, issues);
    }

    /// <summary>Arredonda as duas bordas separadamente, para que elementos encostados continuem encostados.</summary>
    private static DotRect ToDots(RectMm rect, PrintResolution resolution)
    {
        var left = resolution.ToDots(rect.X);
        var top = resolution.ToDots(rect.Y);
        return new DotRect(left, top, Math.Max(1, resolution.ToDots(rect.Right) - left), Math.Max(1, resolution.ToDots(rect.Bottom) - top));
    }

    private static SceneFrame CreateFrame(LabelElement element, DotRect bounds, int contentIndex, PrintResolution resolution) => new()
    {
        Bounds = bounds,
        ElementId = element.Id,
        ContentIndex = contentIndex,
        Thickness = TextComponent.GetHighlightStroke(element, resolution),
    };

    private List<SceneItem> LayoutText(
        LabelElement element,
        LabelContent content,
        int contentIndex,
        DotRect bounds,
        PrintResolution resolution,
        bool includePlaceholders,
        List<ValidationIssue> issues)
    {
        var value = ElementTextResolver.GetText(element, content);
        var isPlaceholder = value.Length == 0;
        if (isPlaceholder)
        {
            value = includePlaceholders ? ElementTextResolver.GetPlaceholder(element) : string.Empty;
            if (value.Length == 0)
            {
                return [];
            }
        }

        var layout = text.Layout(value, element, bounds.Width, bounds.Height, resolution);
        if (!isPlaceholder)
        {
            ReportTextIssues(element, layout, issues);
        }

        var items = new List<SceneItem>();
        if (element.Highlight == ElementHighlight.Box)
        {
            items.Add(CreateFrame(element, bounds, contentIndex, resolution) with { IsPlaceholder = isPlaceholder });
        }

        items.Add(new SceneText
        {
            Bounds = bounds,
            ElementId = element.Id,
            ContentIndex = contentIndex,
            IsPlaceholder = isPlaceholder,
            Font = layout.Font,
            Lines = layout.Lines,
            IsInverted = element.Highlight == ElementHighlight.Inverted,
            EffectiveFontSizePt = layout.FontSizePt,
        });
        return items;
    }

    private void ReportTextIssues(LabelElement element, TextLayout layout, List<ValidationIssue> issues)
    {
        var name = element.Kind.ToDisplayName();
        if (!fonts.IsInstalled(element.FontFamily))
        {
            issues.Add(ValidationIssue.Warning(
                "text.font.missing",
                $"{name}: a fonte {element.FontFamily} não está instalada neste computador e foi trocada por {fonts.Resolve(element.FontFamily)}.",
                element.Id));
        }

        if (layout.IsTruncated)
        {
            issues.Add(ValidationIssue.Warning(
                "text.truncated",
                $"{name}: o texto não coube e foi cortado. Aumente o espaço ou diminua a fonte.",
                element.Id));
        }
        else if (layout.FontSizePt < element.FontSizePt)
        {
            var size = layout.FontSizePt.ToString("0.##", MeasurementText.Culture);
            issues.Add(ValidationIssue.Info("text.shrunk", $"{name}: a fonte foi reduzida para {size} pt para o texto caber.", element.Id));
        }
    }

    /// <summary>Valores usados apenas para mostrar, no editor, o espaço que o código ocupará; o verificador é calculado.</summary>
    private static string GetSampleBarcode(BarcodeSymbology symbology) => symbology switch
    {
        BarcodeSymbology.Automatic or BarcodeSymbology.Ean13 => "7891000000007",
        BarcodeSymbology.Ean8 => "7890000",
        BarcodeSymbology.UpcA => "01234567890",
        _ => "12345678",
    };

    private List<SceneItem> LayoutBarcode(
        LabelElement element,
        LabelContent content,
        int contentIndex,
        DotRect bounds,
        PrintResolution resolution,
        bool includePlaceholders,
        List<ValidationIssue> issues)
    {
        var value = ElementTextResolver.GetBarcodeValue(element, content);
        var isPlaceholder = value.Length == 0;
        var problems = isPlaceholder ? [] : issues;
        if (isPlaceholder)
        {
            issues.Add(ValidationIssue.Warning(
                "barcode.empty",
                "Código de barras: nenhum valor informado; a área ficará em branco.",
                element.Id));
        }

        var result = encoder.Encode(element.Symbology, isPlaceholder ? GetSampleBarcode(element.Symbology) : value);
        if (result.Symbol is not { } symbol)
        {
            issues.Add(ValidationIssue.Error("barcode.value", $"Código de barras: {result.Validation.Message}", element.Id));
            return [];
        }

        if ((isPlaceholder && !includePlaceholders)
            || barcode.Layout(symbol, element, bounds.Width, bounds.Height, resolution, problems) is not { } layout)
        {
            return [];
        }

        return
        [
            new SceneBarcode
            {
                Bounds = bounds,
                ElementId = element.Id,
                ContentIndex = contentIndex,
                IsPlaceholder = isPlaceholder,
                Symbol = symbol,
                ModuleDots = layout.ModuleDots,
                Bars = layout.Bars,
                GuardExtensions = layout.GuardExtensions,
                TextFont = layout.TextFont,
                TextLines = layout.TextLines,
            },
        ];
    }
}
