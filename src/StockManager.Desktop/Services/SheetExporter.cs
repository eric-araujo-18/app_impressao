using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;
using LabelStudio.Domain.Enums;
using StockManager.Desktop.ViewModels;

namespace StockManager.Desktop.Services;

/// <summary>
/// Grava em planilha o que uma tela mostra, com os mesmos filtros, para o lojista detalhar no Excel. É o botão "Exportar" das listas e da
/// tela de planilhas.
/// </summary>
public sealed class SheetExporter(IExportService exports, PageServices services)
{
    /// <summary>As planilhas gravadas pelo programa: exportações, relatórios e modelos de importação.</summary>
    public static readonly FileFilter SheetFilter = new("Pasta de Trabalho do Excel", XlsxFile.Extension);

    /// <summary>Uma exportação está em andamento.</summary>
    public bool IsBusy { get; private set; }

    /// <param name="request">O que exportar, com os filtros da tela.</param>
    /// <returns>Verdadeiro quando a planilha foi gravada.</returns>
    public async Task<bool> ExportAsync(ExportRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (IsBusy)
        {
            return false;
        }

        IsBusy = true;
        try
        {
            return await services.Guard.RunAsync(AccessRight.ExchangeData, "exportar planilhas", () => SaveAsync(request)) == true;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task<bool?> SaveAsync(ExportRequest request)
    {
        // A planilha é montada fora da linha da interface: com muitos registros, a janela continua respondendo.
        var result = await Task.Run(() => exports.ExportAsync(request));
        if (!result.Succeeded)
        {
            services.Notifications.ShowError(result.ErrorMessage);
            return false;
        }

        var title = ExportService.GetTitle(request.Kind).ToLowerInvariant();
        var file = result.Value!;
        if (services.Files.PickFileToSave($"Exportar {title}", file.FileName, SheetFilter) is not { } path)
        {
            return false;
        }

        try
        {
            await File.WriteAllBytesAsync(path, file.Content);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            services.Notifications.ShowError(
                "Não foi possível gravar a planilha. Se um arquivo com esse nome estiver aberto no Excel, feche-o, ou escolha outro nome.");
            return false;
        }

        var rows = file.Rows switch
        {
            0 => "sem nenhuma linha: não há dados com esses filtros",
            1 => "com 1 linha",
            _ => $"com {file.Rows:N0} linhas",
        };
        services.Notifications.ShowSuccess($"Planilha de {title} gravada, {rows}.", "Abrir a pasta", () => AppLifetime.OpenPath(Path.GetDirectoryName(path)!));
        return true;
    }
}
