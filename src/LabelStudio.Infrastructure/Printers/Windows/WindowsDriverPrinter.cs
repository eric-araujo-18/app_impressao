using System.ComponentModel;
using System.Drawing.Printing;
using System.Runtime.InteropServices;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Printing;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Printers.Common;
using static LabelStudio.Infrastructure.Printers.Windows.GdiNative;

namespace LabelStudio.Infrastructure.Printers.Windows;

/// <summary>
/// Impressão pelo driver instalado. A imagem de 1 bit é gerada na resolução do próprio driver e transferida sem
/// redimensionamento; só quando o driver usa uma resolução muito alta há ampliação por um fator inteiro.
/// </summary>
public sealed class WindowsDriverPrinter(ILabelRasterizer rasterizer) : IWindowsDriverPrinter
{
    private const double HundredthsPerMillimeter = 100 / 25.4;

    /// <summary>A partir deste tamanho (A5) o papel é considerado uma folha, que não deve ser trocada pelo tamanho da etiqueta.</summary>
    private const double SheetWidthMm = 140;
    private const double SheetHeightMm = 200;

    public WindowsDriverInfo? GetInfo(string queueName)
    {
        var settings = new PrinterSettings { PrinterName = queueName };
        if (!settings.IsValid)
        {
            return null;
        }

        using var context = CreateDC("WINSPOOL", queueName, null, 0);
        if (context.IsInvalid)
        {
            return null;
        }

        var dpi = GetDeviceCaps(context, DeviceCapability.DpiX);
        var width = GetDeviceCaps(context, DeviceCapability.HorizontalResolution);
        return dpi <= 0 ? null : new WindowsDriverInfo(dpi, PrintResolution.FromDpi(dpi).ToMillimeters(width));
    }

    public async Task<PrintResult> PrintAsync(PrintPlan plan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var startedAt = DateTime.UtcNow;
        var jobId = await Task.Run(() => Print(plan, outputFile: null, cancellationToken), cancellationToken);
        return await SpoolerJobMonitor.WaitAsync(plan.Printer.QueueName, jobId, startedAt, cancellationToken);
    }

    /// <param name="plan">Impressão planejada.</param>
    /// <param name="outputFile">Arquivo que recebe a saída no lugar da porta; usado nos testes automatizados.</param>
    /// <param name="cancellationToken">Interrompe entre uma página e outra.</param>
    /// <returns>Número do trabalho na fila.</returns>
    internal int Print(PrintPlan plan, string? outputFile, CancellationToken cancellationToken)
    {
        var queueName = plan.Printer.QueueName;
        var settings = new PrinterSettings { PrinterName = queueName };
        if (!settings.IsValid)
        {
            throw new PrinterCommunicationException($"A impressora \"{queueName}\" não foi encontrada no Windows. Confira se ela está instalada.");
        }

        var isSheet = IsSheet(settings.DefaultPageSettings.PaperSize);
        using var context = CreateContext(settings, isSheet ? null : plan.Scene.Pages[0].Size);
        var documentName = string.IsNullOrWhiteSpace(plan.Document.Name) ? "LabelStudio" : $"LabelStudio - {plan.Document.Name}";
        var jobId = StartDocument(context, documentName, outputFile);
        try
        {
            foreach (var run in PrintSequencer.GetRuns(plan))
            {
                var bitmap = rasterizer.Rasterize(run.Page);
                for (var copy = 0; copy < run.Quantity; copy++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    PrintPage(context, bitmap, plan.Scene.Resolution, isSheet);
                }
            }

            Check(EndDoc(context), "O Windows não concluiu o trabalho de impressão.");
            return jobId;
        }
        catch
        {
            _ = AbortDoc(context);
            throw;
        }
    }

    private static bool IsSheet(PaperSize paper) =>
        paper.Width / HundredthsPerMillimeter >= SheetWidthMm && paper.Height / HundredthsPerMillimeter >= SheetHeightMm;

    /// <summary>Cria o contexto com as preferências do usuário no driver e, em papel de etiquetas, com o tamanho do formulário.</summary>
    private static SafeDeviceContext CreateContext(PrinterSettings settings, SizeMm? labelSize)
    {
        var page = (PageSettings)settings.DefaultPageSettings.Clone();
        if (labelSize is { } size)
        {
            page.Landscape = false;
            page.PaperSize = new PaperSize(
                "Etiqueta",
                (int)Math.Round(size.Width * HundredthsPerMillimeter),
                (int)Math.Round(size.Height * HundredthsPerMillimeter));
        }

        var deviceMode = settings.GetHdevmode(page);
        try
        {
            var context = CreateDC("WINSPOOL", settings.PrinterName, null, GlobalLock(deviceMode));
            return context.IsInvalid
                ? throw CreateException($"O driver da impressora \"{settings.PrinterName}\" não respondeu.")
                : context;
        }
        finally
        {
            GlobalUnlock(deviceMode);
            _ = GlobalFree(deviceMode);
        }
    }

    private static unsafe int StartDocument(SafeDeviceContext context, string documentName, string? outputFile)
    {
        fixed (char* name = documentName)
        fixed (char* file = outputFile)
        {
            var info = new DocumentInfo { Size = sizeof(DocumentInfo), DocumentName = name, OutputFile = file };
            var jobId = StartDoc(context, in info);
            if (jobId > 0)
            {
                return jobId;
            }

            throw Marshal.GetLastPInvokeError() == ErrorCancelled
                ? new PrinterCommunicationException("A impressão foi cancelada.")
                : CreateException("O Windows não aceitou o trabalho de impressão.");
        }
    }

    private static unsafe void PrintPage(SafeDeviceContext context, MonochromeBitmap bitmap, PrintResolution resolution, bool isSheet)
    {
        Check(StartPage(context), "O driver não aceitou a página.");

        // Em rolos, a origem é a borda física do papel; em folhas, o início da área que a impressora alcança.
        var offsetX = isSheet ? 0 : -GetDeviceCaps(context, DeviceCapability.PhysicalOffsetX);
        var offsetY = isSheet ? 0 : -GetDeviceCaps(context, DeviceCapability.PhysicalOffsetY);
        var width = Scale(bitmap.Width, GetDeviceCaps(context, DeviceCapability.DpiX), resolution);
        var height = Scale(bitmap.Height, GetDeviceCaps(context, DeviceCapability.DpiY), resolution);
        _ = SetStretchBltMode(context, ColorOnColor);

        var (pixels, info) = ToDeviceIndependentBitmap(bitmap, resolution);
        fixed (byte* bits = pixels)
        {
            var lines = StretchDIBits(
                context, offsetX, offsetY, width, height, 0, 0, bitmap.Width, bitmap.Height, bits, in info, 0, SourceCopy);
            Check(lines, "O driver não aceitou a imagem da etiqueta.");
        }

        Check(EndPage(context), "O driver não concluiu a página.");
    }

    /// <summary>Tamanho em pontos do driver; quando as resoluções coincidem, cada ponto da imagem é um ponto do papel.</summary>
    private static int Scale(int dots, int deviceDpi, PrintResolution resolution) =>
        deviceDpi == resolution.Dpi
            ? dots
            : (int)Math.Round(dots / resolution.DotsPerMillimeter * PrintResolution.FromDpi(deviceDpi).DotsPerMillimeter);

    /// <summary>DIB de 1 bit com linhas de baixo para cima e múltiplas de 4 bytes, o formato aceito por todos os drivers.</summary>
    private static (byte[] Pixels, BitmapInfo Info) ToDeviceIndependentBitmap(MonochromeBitmap bitmap, PrintResolution resolution)
    {
        var stride = (bitmap.Stride + 3) / 4 * 4;
        var pixels = new byte[stride * bitmap.Height];
        for (var y = 0; y < bitmap.Height; y++)
        {
            bitmap.GetRow(y).CopyTo(pixels.AsSpan((bitmap.Height - 1 - y) * stride));
        }

        var dotsPerMeter = (int)Math.Round(resolution.DotsPerMillimeter * 1000);
        return (pixels, new BitmapInfo
        {
            HeaderSize = 40,
            Width = bitmap.Width,
            Height = bitmap.Height,
            Planes = 1,
            BitCount = 1,
            ImageSize = (uint)pixels.Length,
            PixelsPerMeterX = dotsPerMeter,
            PixelsPerMeterY = dotsPerMeter,
            UsedColors = 2,
            WhiteColor = 0x00FFFFFF,
            BlackColor = 0,
        });
    }

    private static void Check(int result, string message)
    {
        if (result <= 0)
        {
            throw CreateException(message);
        }
    }

    private static PrinterCommunicationException CreateException(string message) =>
        new(message, new Win32Exception(Marshal.GetLastPInvokeError()));
}
