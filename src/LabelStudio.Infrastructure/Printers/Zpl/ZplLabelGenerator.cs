using System.Globalization;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Printing;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Printers.Common;

namespace LabelStudio.Infrastructure.Printers.Zpl;

/// <summary>
/// Gera ZPL II. A configuração inicial usa os mesmos comandos que o driver oficial da Elgin para Linux envia à L42 Pro Full
/// (^PW, ^MT, ^MN, ^LL, ~TA, ^MM, ^PR, ~SD) e as imagens usam ^GF, também presente nele.
/// </summary>
public sealed class ZplLabelGenerator(ILabelRasterizer rasterizer) : INativeLabelGenerator
{
    /// <summary>Limite de bytes por comando ^GF na referência ZPL II; imagens maiores são divididas em faixas.</summary>
    private const int MaxGraphicBytes = 99_999;

    private readonly SceneDecomposer _decomposer = new(rasterizer);

    public PrinterLanguage Language => PrinterLanguage.Zpl;

    public IReadOnlyList<ValidationIssue> Check(PrintPlan plan) => [];

    public NativePrintJob Generate(PrintPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        using var buffer = new CommandBuffer("\r\n");
        WriteSetup(buffer, plan);

        // Pela serial os dados binários poderiam conter os caracteres do controle de fluxo: usa-se hexadecimal.
        var useHexadecimal = plan.Printer.ConnectionKind == PrinterConnectionKind.Serial;
        var pages = new Dictionary<ScenePage, DecomposedPage>(ReferenceEqualityComparer.Instance);
        foreach (var run in PrintSequencer.GetRuns(plan))
        {
            if (!pages.TryGetValue(run.Page, out var page))
            {
                page = _decomposer.Decompose(run.Page, plan.Settings.OutputStyle, CanEncode);
                pages.Add(run.Page, page);
            }

            WriteLabel(buffer, page, run.Quantity, useHexadecimal);
        }

        return new NativePrintJob { Data = buffer.ToArray(), Listing = buffer.Listing };
    }

    private static void WriteSetup(CommandBuffer buffer, PrintPlan plan)
    {
        var settings = plan.Settings;
        var page = plan.Scene.Pages[0];
        buffer.Line("^XA").Line($"^PW{page.WidthDots}");
        if (settings.Method != PrintMethod.PrinterDefault)
        {
            buffer.Line(settings.Method == PrintMethod.DirectThermal ? "^MTD" : "^MTT");
        }

        switch (settings.Sensing)
        {
            case MediaSensing.Gap:
                buffer.Line("^MNY");
                break;
            case MediaSensing.BlackMark:
                buffer.Line("^MNM");
                break;
            case MediaSensing.Continuous:
                // O comprimento só é informado em papel contínuo; nos demais a impressora usa o que mediu na calibração.
                buffer.Line($"^MNN^LL{page.HeightDots + plan.Scene.Resolution.ToDots(settings.GapMm)}");
                break;
        }

        if (settings.TearOffAdjustMm is { } adjust)
        {
            var dots = Math.Clamp(plan.Scene.Resolution.ToDots(adjust), -120, 120);
            buffer.Line("~TA" + dots.ToString("000;-000", CultureInfo.InvariantCulture));
        }

        if (settings.PostPrint != PostPrintAction.PrinterDefault)
        {
            buffer.Line(settings.PostPrint == PostPrintAction.PeelOff ? "^MMP" : "^MMT");
        }

        if (settings.SpeedIps is { } speed)
        {
            buffer.Line($"^PR{speed}");
        }

        if (settings.Darkness is { } darkness)
        {
            buffer.Line("~SD" + darkness.ToString("00", CultureInfo.InvariantCulture));
        }

        buffer.Line("^XZ");
    }

    private static void WriteLabel(CommandBuffer buffer, DecomposedPage page, int quantity, bool useHexadecimal)
    {
        // ^LH0,0 anula um deslocamento deixado por outro programa.
        buffer.Line("^XA").Line("^LH0,0");
        foreach (var rectangle in page.Rectangles)
        {
            var thickness = Math.Min(rectangle.Width, rectangle.Height);
            buffer.Line($"^FO{rectangle.X},{rectangle.Y}^GB{rectangle.Width},{rectangle.Height},{thickness}^FS");
        }

        foreach (var barcode in page.Barcodes)
        {
            WriteBarcode(buffer, barcode);
        }

        foreach (var graphic in page.Graphics)
        {
            WriteGraphic(buffer, graphic, useHexadecimal);
        }

        buffer.Line($"^PQ{quantity}").Line("^XZ");
    }

    private static bool CanEncode(SceneBarcode barcode) =>
        barcode.Symbol.Symbology != BarcodeSymbology.Code128 || ZplCode128Encoder.TryEncode(barcode.Symbol.Codewords, out _);

    private static void WriteBarcode(CommandBuffer buffer, SceneBarcode barcode)
    {
        var origin = barcode.ToPage(barcode.Bars);
        var height = barcode.Bars.Height;
        var rotation = barcode.Rotation switch
        {
            LabelOrientation.Rotated90 => 'R',
            LabelOrientation.Rotated180 => 'I',
            LabelOrientation.Rotated270 => 'B',
            _ => 'N',
        };

        // Nas simbologias com verificador, a impressora o calcula a partir dos demais dígitos.
        var data = barcode.Symbol.Data;
        var (command, field) = barcode.Symbol.Symbology switch
        {
            BarcodeSymbology.Ean13 => ($"^BE{rotation},{height},N,N", data[..12]),
            BarcodeSymbology.Ean8 => ($"^B8{rotation},{height},N,N", data[..7]),
            BarcodeSymbology.UpcA => ($"^BU{rotation},{height},N,N,N", data[..11]),
            BarcodeSymbology.Code39 => ($"^B3{rotation},N,{height},N,N", data),
            _ => ($"^BC{rotation},{height},N,N,N", ZplCode128Encoder.TryEncode(barcode.Symbol.Codewords, out var text) ? text : data),
        };

        // Proporção 2,0 entre barras largas e estreitas: a mesma usada pelo codificador em CODE 39.
        buffer.Line($"^FO{origin.X},{origin.Y}^BY{barcode.ModuleDots},2.0,{height}");
        buffer.Line($"{command}^FD{field}^FS");
    }

    private static void WriteGraphic(CommandBuffer buffer, SceneGraphic graphic, bool useHexadecimal)
    {
        var bitmap = graphic.Bitmap;
        var rowsPerBand = Math.Max(1, MaxGraphicBytes / bitmap.Stride);
        for (var top = 0; top < bitmap.Height; top += rowsPerBand)
        {
            var rows = Math.Min(rowsPerBand, bitmap.Height - top);
            var data = bitmap.Data.Slice(top * bitmap.Stride, rows * bitmap.Stride);
            var position = string.Create(CultureInfo.InvariantCulture, $"^FO{graphic.X},{graphic.Y + top}");
            var size = string.Create(CultureInfo.InvariantCulture, $"{data.Length},{data.Length},{bitmap.Stride},");
            if (useHexadecimal)
            {
                buffer.Text($"{position}^GFA,{size}", Convert.ToHexString(data), "^FS");
            }
            else
            {
                buffer.Binary($"{position}^GFB,{size}", data, "^FS");
            }
        }
    }
}
