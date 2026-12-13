using System.Globalization;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Printing;

namespace LabelStudio.Application.UseCases;

/// <summary>Salva em arquivo o que foi planejado para a impressão.</summary>
public sealed class ExportLabelUseCase(
    ILabelRasterizer rasterizer,
    ILabelImageWriter imageWriter,
    IPrinterService printerService)
{
    /// <summary>Grava um PNG por formulário; havendo mais de um, acrescenta um número ao nome.</summary>
    /// <returns>Arquivos gravados.</returns>
    public async Task<IReadOnlyList<string>> SavePngAsync(PrintPlan plan, string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var files = new List<string>();
        var pages = plan.Scene.Pages;
        for (var index = 0; index < pages.Count; index++)
        {
            var file = pages.Count == 1 ? path : AddNumber(path, index + 1);
            var page = pages[index];
            var png = await Task.Run(() => imageWriter.WritePng(rasterizer.Rasterize(page), plan.Scene.Resolution), cancellationToken);
            await File.WriteAllBytesAsync(file, png, cancellationToken);
            files.Add(file);
        }

        return files;
    }

    /// <summary>Grava um PDF vetorial em tamanho real.</summary>
    public async Task SavePdfAsync(PrintPlan plan, string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        using var buffer = new MemoryStream();
        await Task.Run(() => imageWriter.WritePdf(plan.Scene, buffer), cancellationToken);
        await File.WriteAllBytesAsync(path, buffer.ToArray(), cancellationToken);
    }

    /// <summary>Grava os bytes exatos que seriam enviados à impressora.</summary>
    /// <returns>Falso quando a impressora usa o driver do Windows e não há comandos nativos.</returns>
    public async Task<bool> SaveCommandsAsync(PrintPlan plan, string path, CancellationToken cancellationToken = default)
    {
        var job = printerService.GenerateCommands(plan);
        if (job is null)
        {
            return false;
        }

        await File.WriteAllBytesAsync(path, job.Data, cancellationToken);
        return true;
    }

    private static string AddNumber(string path, int number)
    {
        var name = $"{Path.GetFileNameWithoutExtension(path)}-{number.ToString("000", CultureInfo.InvariantCulture)}{Path.GetExtension(path)}";
        return Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, name);
    }
}
