using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Printing;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Printing;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Printers.Common;

namespace LabelStudio.Infrastructure.Printers.Epl;

/// <summary>
/// Gera EPL2 e PPLB. Sem confirmação física na L42 Pro Full: os comandos seguem as referências públicas das linguagens.
/// </summary>
internal sealed class EplLabelGenerator(ILabelRasterizer rasterizer, EplDialect dialect) : INativeLabelGenerator
{
    private const int MaxQuantityPerCommand = 65_535;

    private static readonly ValueRange DarknessRange = new(0, 15);

    private readonly SceneDecomposer _decomposer = new(rasterizer);

    public PrinterLanguage Language => dialect.Language;

    public IReadOnlyList<ValidationIssue> Check(PrintPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var issues = new List<ValidationIssue>();
        if (plan.Settings is { Method: PrintMethod.PrinterDefault, PostPrint: PostPrintAction.PeelOff })
        {
            issues.Add(ValidationIssue.Warning(
                "epl.peeloff.method",
                $"Em {dialect.Language.ToString().ToUpperInvariant()}, escolha também o método de impressão para ativar o Peel Off."));
        }

        if (plan.Settings.TearOffAdjustMm is { } adjust && adjust != 0)
        {
            issues.Add(ValidationIssue.Info("epl.tearoff", "O ajuste da posição de destaque só é enviado em ZPL."));
        }

        return issues;
    }

    public NativePrintJob Generate(PrintPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        using var buffer = new CommandBuffer("\n");
        WriteSetup(buffer, plan);

        var pages = new Dictionary<ScenePage, DecomposedPage>(ReferenceEqualityComparer.Instance);
        foreach (var run in PrintSequencer.GetRuns(plan))
        {
            if (!pages.TryGetValue(run.Page, out var page))
            {
                page = _decomposer.Decompose(run.Page, plan.Settings.OutputStyle, CanEncode);
                pages.Add(run.Page, page);
            }

            WriteLabel(buffer, plan, run, page);
        }

        return new NativePrintJob { Data = buffer.ToArray(), Listing = buffer.Listing };
    }

    private void WriteSetup(CommandBuffer buffer, PrintPlan plan)
    {
        // A linha vazia encerra um comando incompleto que tenha ficado no buffer da impressora.
        buffer.Line(string.Empty).Line("N");

        // A referência EPL2 recomenda R em mecanismos alinhados à esquerda; em papel centralizado, q calcula a margem.
        buffer.Line(plan.Profile.IsMediaLeftAligned ? "R0,0" : FormattableString.Invariant($"q{plan.Scene.Pages[0].WidthDots}"));
        buffer.Line("ZT");
        var settings = plan.Settings;
        if (settings.SpeedIps is { } speed)
        {
            buffer.Line($"S{speed}");
        }

        if (settings.Darkness is { } darkness)
        {
            buffer.Line($"D{(plan.Profile.Darkness ?? DarknessRange).ScaleTo(darkness, DarknessRange)}");
        }

        // "O" redefine todas as opções de uma vez, por isso só é enviado quando o método de impressão foi escolhido.
        if (settings.Method != PrintMethod.PrinterDefault)
        {
            var options = settings.Method == PrintMethod.DirectThermal ? "D" : string.Empty;
            if (settings.PostPrint == PostPrintAction.PeelOff)
            {
                options += options.Length > 0 ? "," + dialect.PeelOffOption : dialect.PeelOffOption.ToString();
            }

            buffer.Line("O" + options);
        }
    }

    private static void WriteLabel(CommandBuffer buffer, PrintPlan plan, PrintRun run, DecomposedPage page)
    {
        buffer.Line("N").Line(GetFormLength(plan, run.Page, page));
        foreach (var rectangle in page.Rectangles)
        {
            buffer.Line($"LO{rectangle.X},{rectangle.Y},{rectangle.Width},{rectangle.Height}");
        }

        foreach (var barcode in page.Barcodes)
        {
            WriteBarcode(buffer, barcode);
        }

        foreach (var graphic in page.Graphics)
        {
            WriteGraphic(buffer, graphic);
        }

        for (var remaining = run.Quantity; remaining > 0; remaining -= MaxQuantityPerCommand)
        {
            buffer.Line($"P{Math.Min(remaining, MaxQuantityPerCommand)}");
        }
    }

    /// <summary>Comprimento do formulário e gap; em papel contínuo, a distância avançada depois da última linha impressa.</summary>
    private static string GetFormLength(PrintPlan plan, ScenePage page, DecomposedPage content)
    {
        var gap = plan.Scene.Resolution.ToDots(plan.Settings.GapMm);
        switch (plan.Settings.Sensing)
        {
            case MediaSensing.Continuous:
                var bottoms = content.Rectangles.Select(rectangle => rectangle.Bottom)
                    .Concat(content.Barcodes.Select(barcode => barcode.ToPage(barcode.Bars).Bottom))
                    .Concat(content.Graphics.Select(graphic => graphic.Y + graphic.Bitmap.Height));
                var lastInk = bottoms.DefaultIfEmpty(0).Max();
                return FormattableString.Invariant($"Q{Math.Max(0, page.HeightDots - lastInk) + gap},0");
            case MediaSensing.BlackMark:
                return FormattableString.Invariant($"Q{page.HeightDots},B{gap}");
            default:
                return FormattableString.Invariant($"Q{page.HeightDots},{gap}");
        }
    }

    /// <summary>
    /// Códigos girados seguem como imagem: a posição de referência do comando B muda com o giro e difere entre emulações.
    /// Em CODE 128 só se usa o comando nativo quando o símbolo inteiro está em um único conjunto, que é forçado no comando.
    /// </summary>
    private static bool CanEncode(SceneBarcode barcode) =>
        barcode.Rotation == LabelOrientation.Normal
        && (barcode.Symbol.Symbology != BarcodeSymbology.Code128 || GetCode128Type(barcode.Symbol.Codewords) is not null);

    private static string? GetCode128Type(IReadOnlyList<int> codewords)
    {
        const int StartB = 104;
        const int StartC = 105;
        const int FirstSpecialB = 95;
        const int FirstSpecialC = 100;
        return codewords.Count < 2 ? null : codewords[0] switch
        {
            StartB when codewords.Skip(1).All(value => value < FirstSpecialB) => "1B",
            StartC when codewords.Skip(1).All(value => value < FirstSpecialC) => "1C",
            _ => null,
        };
    }

    private static void WriteBarcode(CommandBuffer buffer, SceneBarcode barcode)
    {
        var origin = barcode.ToPage(barcode.Bars);
        var module = barcode.ModuleDots;
        var data = barcode.Symbol.Data;
        var (type, field) = barcode.Symbol.Symbology switch
        {
            BarcodeSymbology.Ean13 => ("E30", data[..12]),
            BarcodeSymbology.Ean8 => ("E80", data[..7]),
            BarcodeSymbology.UpcA => ("UA0", data[..11]),
            BarcodeSymbology.Code39 => ("3", data),
            _ => (GetCode128Type(barcode.Symbol.Codewords) ?? "1", data),
        };
        var escaped = field.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
        buffer.Line($"B{origin.X},{origin.Y},0,{type},{module},{module * 2},{barcode.Bars.Height},N,\"{escaped}\"");
    }

    /// <summary>Em GW a polaridade é invertida (1 é branco) e a imagem começa em um múltiplo de 8 pontos.</summary>
    private static void WriteGraphic(CommandBuffer buffer, SceneGraphic graphic)
    {
        var shift = graphic.X % 8;
        var bitmap = shift == 0
            ? graphic.Bitmap
            : graphic.Bitmap.Crop(new DotRect(-shift, 0, graphic.Bitmap.Width + shift, graphic.Bitmap.Height));
        var inverted = new byte[bitmap.Data.Length];
        for (var index = 0; index < inverted.Length; index++)
        {
            inverted[index] = (byte)~bitmap.Data[index];
        }

        buffer.Binary(FormattableString.Invariant($"GW{graphic.X - shift},{graphic.Y},{bitmap.Stride},{bitmap.Height},"), inverted, string.Empty);
    }
}
