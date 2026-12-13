using System.Globalization;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Printing;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Printers.Common;

namespace LabelStudio.Infrastructure.Printers.Ppla;

/// <summary>
/// Gera PPLA com as fontes e os códigos de barras internos da impressora. A documentação da Elgin informa que imagens
/// carregadas em PPLA só aparecem depois de reiniciar a L42 Pro, por isso o texto não pode ser enviado como gráfico e o
/// resultado é aproximado. É a última opção entre as linguagens.
/// </summary>
public sealed class PplaLabelGenerator : INativeLabelGenerator
{
    private const char Stx = '\x02';
    private const int TenthsPerMillimeter = 10;
    private const int MaxQuantityPerFormat = 9999;

    /// <summary>Maior distância em que a impressora procura o gap: 12 polegadas, conforme a referência.</summary>
    private const int MaxSearchLength = 3048;

    private static readonly ValueRange HeatRange = new(0, 20);

    /// <summary>Corpos disponíveis na fonte interna 9 (ASD suave) e o código de cada um.</summary>
    private static readonly (double Points, string Code)[] FontSizes =
    [
        (5, "000"), (6, "001"), (8, "002"), (10, "003"), (12, "004"), (14, "005"),
        (18, "006"), (24, "007"), (30, "008"), (36, "009"), (48, "010"),
    ];

    public PrinterLanguage Language => PrinterLanguage.Ppla;

    public IReadOnlyList<ValidationIssue> Check(PrintPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var issues = new List<ValidationIssue>
        {
            ValidationIssue.Warning(
                "ppla.fonts",
                "Em PPLA a impressora usa as próprias fontes, sem acentos: o resultado será diferente do mostrado na tela. Prefira ZPL."),
        };
        if (plan.Document.Orientation != LabelOrientation.Normal)
        {
            issues.Add(ValidationIssue.Error("ppla.rotation", "Etiquetas giradas não são suportadas em PPLA. Escolha a linguagem ZPL."));
        }

        return issues;
    }

    public NativePrintJob Generate(PrintPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        using var buffer = new CommandBuffer("\r");
        WriteSetup(buffer, plan);
        foreach (var run in PrintSequencer.GetRuns(plan))
        {
            for (var remaining = run.Quantity; remaining > 0; remaining -= MaxQuantityPerFormat)
            {
                WriteLabel(buffer, plan, run.Page, Math.Min(remaining, MaxQuantityPerFormat));
            }
        }

        // Devolve a unidade padrão (polegadas), esperada por outros programas.
        buffer.Line(Stx + "n");
        return new NativePrintJob { Data = buffer.ToArray(), Listing = buffer.Listing };
    }

    private static void WriteSetup(CommandBuffer buffer, PrintPlan plan)
    {
        var page = plan.Scene.Pages[0];
        var height = ToTenths(plan, page.HeightDots);
        var gap = (int)Math.Round(plan.Settings.GapMm * TenthsPerMillimeter);
        buffer.Line(Stx + "m");
        switch (plan.Settings.Sensing)
        {
            case MediaSensing.Gap:
                buffer.Line(Stx + "e");
                break;
            case MediaSensing.BlackMark:
                buffer.Line(Stx + "r");
                break;
            case MediaSensing.Continuous:
                buffer.Line(Stx + "c" + Digits(height + gap, 4));
                break;
        }

        if (plan.Settings.Sensing != MediaSensing.Continuous)
        {
            buffer.Line(Stx + "M" + Digits(Math.Min(MaxSearchLength, (2 * height) + gap), 4));
        }

        buffer.Line(Stx + "KW" + Digits(ToTenths(plan, page.WidthDots), 4));
        if (plan.Settings.Method != PrintMethod.PrinterDefault)
        {
            buffer.Line(Stx + (plan.Settings.Method == PrintMethod.DirectThermal ? "MTD" : "MTT"));
        }
    }

    private static void WriteLabel(CommandBuffer buffer, PrintPlan plan, ScenePage page, int quantity)
    {
        // A2: elementos sobrepostos se somam, em vez de inverter a cor um do outro.
        buffer.Line(Stx + "L").Line("D11").Line("A2");
        if (plan.Settings.Darkness is { } darkness)
        {
            buffer.Line("H" + Digits((plan.Profile.Darkness ?? HeatRange).ScaleTo(darkness, HeatRange), 2));
        }

        if (plan.Settings.SpeedIps is { } speed)
        {
            // A = 1 pol./s e cada letra seguinte acrescenta meia polegada.
            buffer.Line("P" + (char)('A' + (2 * (Math.Clamp(speed, 1, 10) - 1))));
        }

        foreach (var item in page.PrintableItems.Where(item => page.Area.Contains(item.Bounds)))
        {
            WriteItem(buffer, plan, page, item);
        }

        buffer.Line("Q" + Digits(quantity, 4)).Line("E");
    }

    private static void WriteItem(CommandBuffer buffer, PrintPlan plan, ScenePage page, SceneItem item)
    {
        switch (item)
        {
            case SceneFill:
                WriteRectangle(buffer, plan, page, item.Bounds);
                break;
            case SceneFrame frame:
                foreach (var stroke in frame.GetStrokes().Where(stroke => !stroke.IsEmpty))
                {
                    WriteRectangle(buffer, plan, page, stroke);
                }

                break;
            case SceneText text:
                WriteText(buffer, plan, page, text.Bounds, text.Lines, text.EffectiveFontSizePt);
                break;
            case SceneBarcode barcode:
                WriteBarcode(buffer, plan, page, barcode);
                break;
        }
    }

    private static void WriteRectangle(CommandBuffer buffer, PrintPlan plan, ScenePage page, DotRect area)
    {
        var width = Math.Max(1, ToTenths(plan, area.Width));
        var height = Math.Max(1, ToTenths(plan, area.Height));
        buffer.Line($"1X11000{GetPosition(plan, page, area.X, area.Bottom)}l{Digits(width, 4)}{Digits(height, 4)}");
    }

    private static void WriteText(
        CommandBuffer buffer,
        PrintPlan plan,
        ScenePage page,
        DotRect bounds,
        IReadOnlyList<SceneTextLine> lines,
        double sizePt)
    {
        var code = FontSizes.LastOrDefault(size => size.Points <= sizePt + 0.01, FontSizes[0]).Code;
        foreach (var line in lines)
        {
            var text = AsciiText.Fold(line.Text).Trim();
            if (text.Length > 0)
            {
                var position = GetPosition(plan, page, bounds.X + line.X, bounds.Y + line.Baseline);
                buffer.Line($"1911{code}{position}{text}");
            }
        }
    }

    private static void WriteBarcode(CommandBuffer buffer, PrintPlan plan, ScenePage page, SceneBarcode barcode)
    {
        var bars = barcode.ToPage(barcode.Bars);
        var data = barcode.Symbol.Data;

        // Letras minúsculas selecionam a versão sem os números, que são impressos como texto logo abaixo.
        var (type, wide, field) = barcode.Symbol.Symbology switch
        {
            BarcodeSymbology.Code39 => ('a', 2, data),
            BarcodeSymbology.UpcA => ('b', 3, data[..11]),
            BarcodeSymbology.Ean13 => ('f', 3, data[..12]),
            BarcodeSymbology.Ean8 => ('g', 3, data[..7]),
            _ => data.Length % 2 == 0 && data.All(char.IsAsciiDigit) ? ('e', 2, "C" + data) : ('e', 2, "B" + data),
        };
        var position = GetPosition(plan, page, bars.X, bars.Bottom);
        var height = Digits(Math.Min(999, ToTenths(plan, bars.Height)), 3);
        buffer.Line($"1{type}{Multiplier(wide * barcode.ModuleDots)}{Multiplier(barcode.ModuleDots)}{height}{position}{field}");
        if (barcode.TextFont is { } font)
        {
            WriteText(buffer, plan, page, barcode.Bounds, barcode.TextLines, plan.Scene.Resolution.DotsToPoints(font.SizeDots));
        }
    }

    /// <summary>Coordenadas linha/coluna em décimos de milímetro, com origem no canto inferior esquerdo.</summary>
    private static string GetPosition(PrintPlan plan, ScenePage page, double x, double bottom) =>
        Digits(ToTenths(plan, page.HeightDots - bottom), 4) + Digits(ToTenths(plan, x), 4);

    private static int ToTenths(PrintPlan plan, double dots) =>
        Math.Max(0, (int)Math.Round(plan.Scene.Resolution.ToMillimeters(dots) * TenthsPerMillimeter, MidpointRounding.AwayFromZero));

    private static string Digits(int value, int length) =>
        Math.Clamp(value, 0, (int)Math.Pow(10, length) - 1).ToString(CultureInfo.InvariantCulture).PadLeft(length, '0');

    /// <summary>De 0 a 9 o próprio número; de 10 a 24, as letras de A a O.</summary>
    private static char Multiplier(int value)
    {
        var limited = Math.Clamp(value, 1, 24);
        return (char)(limited < 10 ? '0' + limited : 'A' + limited - 10);
    }
}
