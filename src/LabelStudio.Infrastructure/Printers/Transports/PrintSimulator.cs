using System.Globalization;
using System.Text;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Application.Printing;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Infrastructure.Printers.Common;

namespace LabelStudio.Infrastructure.Printers.Transports;

/// <summary>
/// Simulação explícita: grava as imagens e os comandos em uma pasta e informa que nada foi impresso. Serve para conferir
/// etiquetas sem equipamento e para enviar os comandos ao suporte.
/// </summary>
public sealed class PrintSimulator(
    ILabelRasterizer rasterizer,
    ILabelImageWriter imageWriter,
    IDataLocation location,
    TimeProvider clock) : IPrintSimulator
{
    /// <summary>Lotes grandes repetem o mesmo modelo: as primeiras páginas bastam para conferir.</summary>
    private const int MaxImages = 50;

    public async Task<PrintResult> SimulateAsync(
        PrintPlan plan,
        NativePrintJob? nativeJob,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var folder = CreateFolder();
        var pages = plan.Scene.Pages.Take(MaxImages).ToList();
        for (var index = 0; index < pages.Count; index++)
        {
            var page = pages[index];
            var png = await Task.Run(() => imageWriter.WritePng(rasterizer.Rasterize(page), plan.Scene.Resolution), cancellationToken);
            var name = $"etiqueta-{(index + 1).ToString("000", CultureInfo.InvariantCulture)}.png";
            await File.WriteAllBytesAsync(Path.Combine(folder, name), png, cancellationToken);
        }

        if (nativeJob is not null)
        {
            var extension = plan.Printer.Language.ToString().ToLowerInvariant();
            await File.WriteAllBytesAsync(Path.Combine(folder, $"comandos.{extension}"), nativeJob.Data, cancellationToken);
            await File.WriteAllTextAsync(Path.Combine(folder, "comandos-legiveis.txt"), nativeJob.Listing, cancellationToken);
        }

        await File.WriteAllTextAsync(Path.Combine(folder, "resumo.txt"), CreateSummary(plan), cancellationToken);
        return new PrintResult(
            PrintOutcome.Simulated,
            "Simulação concluída: nada foi enviado a uma impressora. As imagens e os comandos foram gravados em uma pasta.",
            folder);
    }

    private string CreateFolder()
    {
        var name = clock.GetLocalNow().ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture);
        var folder = Path.Combine(location.SimulationDirectory, name);
        for (var number = 2; Directory.Exists(folder); number++)
        {
            folder = Path.Combine(location.SimulationDirectory, $"{name} ({number})");
        }

        Directory.CreateDirectory(folder);
        return folder;
    }

    private static string CreateSummary(PrintPlan plan)
    {
        var summary = new StringBuilder()
            .AppendLine("SIMULAÇÃO - nada foi enviado a uma impressora")
            .AppendLine()
            .AppendLine(CultureInfo.InvariantCulture, $"Impressora: {plan.Printer.Name} ({plan.Profile.DisplayName})")
            .AppendLine(CultureInfo.InvariantCulture, $"Linguagem: {plan.Printer.Language}")
            .AppendLine(CultureInfo.InvariantCulture, $"Resolução: {plan.Scene.Resolution}")
            .AppendLine(CultureInfo.InvariantCulture, $"Ajustes: {plan.Settings.Describe()}")
            .AppendLine(CultureInfo.InvariantCulture, $"Formulários diferentes: {plan.Scene.Pages.Count}")
            .AppendLine(CultureInfo.InvariantCulture, $"Total de etiquetas: {plan.TotalLabels}")
            .AppendLine();
        var number = 0;
        foreach (var run in PrintSequencer.GetRuns(plan).Take(200))
        {
            number++;
            var size = MeasurementText.Size(run.Page.Size.Width, run.Page.Size.Height);
            summary.AppendLine(CultureInfo.InvariantCulture, $"Envio {number}: formulário de {size}, repetido {run.Quantity} vez(es)");
        }

        return summary.ToString();
    }
}
