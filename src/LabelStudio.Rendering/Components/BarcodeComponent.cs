using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Rendering.Components;

/// <summary>Código de barras acomodado na caixa do elemento.</summary>
internal sealed record BarcodeLayout(
    int ModuleDots,
    DotRect Bars,
    IReadOnlyList<DotRect> GuardExtensions,
    SceneFont? TextFont,
    IReadOnlyList<SceneTextLine> TextLines);

/// <summary>Grupo de números sob um trecho das barras, em módulos a partir do início do símbolo.</summary>
internal readonly record struct DigitGroup(string Text, int FirstModule, int ModuleCount, bool IsOutside);

/// <summary>Dimensiona códigos de barras em módulos inteiros, reservando zonas de silêncio e espaço para os números.</summary>
internal sealed class BarcodeComponent(TextComponent text)
{
    /// <summary>Quanto as barras de guarda de EAN e UPC avançam entre os números, em módulos.</summary>
    private const int GuardExtensionModules = 5;

    /// <param name="symbol">Símbolo codificado.</param>
    /// <param name="element">Elemento com tamanho e opções.</param>
    /// <param name="width">Largura da caixa, em pontos.</param>
    /// <param name="height">Altura da caixa, em pontos.</param>
    /// <param name="resolution">Resolução da impressora.</param>
    /// <param name="issues">Recebe os problemas de legibilidade.</param>
    /// <returns>Nulo quando o código não pode ser impresso de forma legível.</returns>
    public BarcodeLayout? Layout(
        BarcodeSymbol symbol,
        LabelElement element,
        int width,
        int height,
        PrintResolution resolution,
        List<ValidationIssue> issues)
    {
        if (ChooseModule(symbol, element, width, resolution, issues) is not { } module)
        {
            return null;
        }

        var totalWidth = symbol.TotalModules * module;
        var left = element.Alignment switch
        {
            TextAlignment.Left => 0,
            TextAlignment.Right => width - totalWidth,
            _ => (width - totalWidth) / 2,
        };
        var barsX = left + (symbol.LeftQuietModules * module);
        var barsWidth = symbol.Modules.Count * module;

        var groups = element.ShowBarcodeText ? GetDigitGroups(symbol) : [];
        var font = groups.Count > 0 ? ChooseFont(groups, element, width, module, resolution) : null;
        var textHeight = font is null ? 0 : (int)Math.Ceiling(text.GetCapHeight(font)) + resolution.ToDots(0.375);
        var barsHeight = height - textHeight;
        if (!CheckHeight(barsHeight, element, resolution, issues))
        {
            return null;
        }

        var bars = new DotRect(barsX, 0, barsWidth, barsHeight);
        if (font is null)
        {
            return new BarcodeLayout(module, bars, [], null, []);
        }

        var extension = Math.Min(GuardExtensionModules * module, textHeight / 2);
        var baseline = height - 0.5;
        return new BarcodeLayout(
            module,
            bars,
            GetGuardExtensions(symbol, bars, module, extension),
            font,
            [.. groups.Select(group => PlaceDigits(group, font, bars, width, module, baseline))]);
    }

    private static int? ChooseModule(
        BarcodeSymbol symbol,
        LabelElement element,
        int width,
        PrintResolution resolution,
        List<ValidationIssue> issues)
    {
        var largest = width / symbol.TotalModules;
        var preferred = element.BarcodeModuleMm is { } requested
            ? Math.Max(1, resolution.ToDots(requested))
            : Math.Max(1, (int)Math.Floor(resolution.ToExactDots(BarcodeSizing.MaxAutomaticModuleMm)));
        var module = Math.Min(preferred, largest);
        var moduleMm = resolution.ToMillimeters(module);
        if (module < 1 || moduleMm < BarcodeSizing.MinModuleMm)
        {
            var smallest = (int)Math.Ceiling(resolution.ToExactDots(BarcodeSizing.MinModuleMm) - 0.001);
            var needed = Math.Ceiling(resolution.ToMillimeters(symbol.TotalModules * smallest) * 10) / 10;
            issues.Add(ValidationIssue.Error(
                "barcode.width",
                largest >= smallest
                    ? "Código de barras: a espessura escolhida é fina demais para ser lida. Escolha uma espessura maior."
                    : $"Código de barras: não cabe com barras legíveis. Deixe o elemento com pelo menos {MeasurementText.Mm(needed)} de largura ou use um código menor.",
                element.Id));
            return null;
        }

        if (element.BarcodeModuleMm is not null && largest < preferred)
        {
            issues.Add(ValidationIssue.Warning(
                "barcode.module.reduced",
                "Código de barras: a espessura escolhida não cabe no elemento e foi reduzida.",
                element.Id));
        }

        if (moduleMm < BarcodeSizing.RecommendedModuleMm)
        {
            issues.Add(ValidationIssue.Warning(
                "barcode.thin",
                $"Código de barras: as barras terão {MeasurementText.Mm(Math.Round(moduleMm, 2))}. Aumente a largura do elemento ou teste a leitura antes de imprimir em quantidade.",
                element.Id));
        }

        return module;
    }

    private static bool CheckHeight(int barsHeight, LabelElement element, PrintResolution resolution, List<ValidationIssue> issues)
    {
        var heightMm = resolution.ToMillimeters(barsHeight);
        if (heightMm < BarcodeSizing.MinBarHeightMm - RectMm.Tolerance)
        {
            issues.Add(ValidationIssue.Error("barcode.height", "Código de barras: aumente a altura do elemento; não há espaço para as barras.", element.Id));
            return false;
        }

        if (heightMm < BarcodeSizing.RecommendedBarHeightMm - RectMm.Tolerance)
        {
            issues.Add(ValidationIssue.Warning(
                "barcode.low",
                $"Código de barras: as barras terão só {MeasurementText.Mm(Math.Round(heightMm, 1))} de altura, o que dificulta a leitura.",
                element.Id));
        }

        return true;
    }

    /// <summary>Distribui os números conforme o padrão visual de cada simbologia.</summary>
    private static List<DigitGroup> GetDigitGroups(BarcodeSymbol symbol) => symbol.Symbology switch
    {
        BarcodeSymbology.Ean13 =>
        [
            new(symbol.Data[..1], 0, 0, IsOutside: true),
            new(symbol.Data[1..7], 3, 42, IsOutside: false),
            new(symbol.Data[7..], 50, 42, IsOutside: false),
        ],
        BarcodeSymbology.Ean8 =>
        [
            new(symbol.Data[..4], 3, 28, IsOutside: false),
            new(symbol.Data[4..], 36, 28, IsOutside: false),
        ],
        BarcodeSymbology.UpcA =>
        [
            new(symbol.Data[..1], 0, 0, IsOutside: true),
            new(symbol.Data[1..6], 10, 35, IsOutside: false),
            new(symbol.Data[6..11], 50, 35, IsOutside: false),
            new(symbol.Data[11..], 95, 0, IsOutside: true),
        ],
        _ => [new(symbol.Data, 0, symbol.Modules.Count, IsOutside: false)],
    };

    private SceneFont ChooseFont(List<DigitGroup> groups, LabelElement element, int width, int module, PrintResolution resolution)
    {
        var sizePt = Math.Clamp(element.FontSizePt, LabelElement.MinFontSizePt, LabelElement.MaxFontSizePt);
        var font = new SceneFont(element.FontFamily, element.IsBold, element.IsItalic, resolution.PointsToDots(sizePt));
        var isFreeText = groups.Count == 1;
        var scale = 1d;
        foreach (var group in groups)
        {
            // Números externos dividem a zona de silêncio; os internos não podem encostar nas barras de guarda.
            var available = isFreeText ? width : (group.IsOutside ? 7 : group.ModuleCount - 2) * module;
            scale = Math.Min(scale, available / Math.Max(1, text.MeasureLine(group.Text, font)));
        }

        return scale < 1 ? font with { SizeDots = font.SizeDots * scale } : font;
    }

    private SceneTextLine PlaceDigits(DigitGroup group, SceneFont font, DotRect bars, int width, int module, double baseline)
    {
        var textWidth = text.MeasureLine(group.Text, font);
        var x = group switch
        {
            { IsOutside: true, FirstModule: 0 } => bars.X - (2 * module) - textWidth,
            { IsOutside: true } => bars.Right + (2 * module),
            _ => bars.X + (group.FirstModule * module) + (((group.ModuleCount * module) - textWidth) / 2),
        };
        return new SceneTextLine(group.Text, Math.Clamp(x, 0, Math.Max(0, width - textWidth)), baseline, textWidth);
    }

    private static List<DotRect> GetGuardExtensions(BarcodeSymbol symbol, DotRect bars, int module, int extension)
    {
        (int Start, int End)[] guards = symbol.Symbology switch
        {
            BarcodeSymbology.Ean13 => [(0, 3), (45, 50), (92, 95)],
            BarcodeSymbology.Ean8 => [(0, 3), (31, 36), (64, 67)],
            BarcodeSymbology.UpcA => [(0, 10), (45, 50), (85, 95)],
            _ => [],
        };
        if (extension <= 0)
        {
            return [];
        }

        return [.. symbol.GetBlackRuns()
            .Where(run => Array.Exists(guards, guard => run.Start >= guard.Start && run.Start + run.Length <= guard.End))
            .Select(run => new DotRect(bars.X + (run.Start * module), bars.Bottom, run.Length * module, extension))];
    }
}
