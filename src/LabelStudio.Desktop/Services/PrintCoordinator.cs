using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Printing;
using LabelStudio.Application.Services;
using LabelStudio.Application.UseCases;
using LabelStudio.Desktop.ViewModels;
using LabelStudio.Desktop.ViewModels.Dialogs;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.Services;

/// <summary>Caminho único entre as telas e a impressão: planeja, mostra a visualização, envia e informa o resultado.</summary>
public sealed class PrintCoordinator(
    IPrinterService printerService,
    ILabelRasterizer rasterizer,
    ExportLabelUseCase export,
    PrintTestLabelUseCase testLabel,
    PrinterSelection printers,
    ISettingsService settings,
    DialogService dialogs,
    IFilePicker files,
    NotificationService notifications,
    NavigationService navigation,
    ErrorReporter errors)
{
    /// <summary>Mostra a visualização de impressão, de onde o usuário pode imprimir ou exportar.</summary>
    public Task ReviewAsync(LabelDocument document, PrintOptions options, PrinterConfiguration? printer = null)
    {
        var target = (printer ?? printers.Current)?.Clone();
        if (target is null)
        {
            notifications.ShowInfo("Adicione uma impressora ou o simulador para continuar.", "Impressoras", () => navigation.GoTo(AppPage.Printers));
            return Task.CompletedTask;
        }

        return ShowAsync(choices => printerService.CreatePlan(document, target, choices), options);
    }

    /// <summary>
    /// Imprime a etiqueta. A visualização é aberta antes quando o usuário prefere conferir ou quando há algo a resolver.
    /// </summary>
    public async Task PrintAsync(LabelDocument document, PrintOptions options)
    {
        if (settings.Current.ReviewBeforePrinting || printers.Current is not { } printer)
        {
            await ReviewAsync(document, options);
            return;
        }

        var target = printer.Clone();
        var plan = await Task.Run(() => printerService.CreatePlan(document, target, options));
        if (plan.Issues.Any(issue => issue.Severity != IssueSeverity.Info))
        {
            await ReviewAsync(document, options);
            return;
        }

        Announce(await printerService.PrintAsync(plan));
    }

    /// <summary>Mostra a etiqueta de teste, que usa o mesmo caminho das etiquetas normais.</summary>
    public Task ReviewTestLabelAsync(PrinterConfiguration printer, SizeMm labelSize)
    {
        var target = printer.Clone();
        return ShowAsync(_ => testLabel.CreatePlan(target, labelSize), PrintOptions.Default);
    }

    private async Task ShowAsync(Func<PrintOptions, PrintPlan> createPlan, PrintOptions options)
    {
        var dialog = new PrintPreviewDialogViewModel(createPlan, options, printerService, rasterizer, export, files, notifications, errors);
        if (await dialogs.ShowAsync(dialog) is { } result)
        {
            Announce(result);
        }
    }

    /// <summary>Informa até onde a impressão comprovadamente chegou; nunca afirma que a etiqueta saiu no papel.</summary>
    private void Announce(PrintResult result)
    {
        switch (result.Outcome)
        {
            case PrintOutcome.Failed:
                notifications.ShowError(result.Message);
                break;
            case PrintOutcome.Simulated:
                notifications.ShowInfo(
                    result.Message,
                    result.Reference.Length > 0 ? "Abrir pasta" : null,
                    () => AppLifetime.OpenPath(result.Reference));
                break;
            default:
                notifications.ShowSuccess(result.Message);
                break;
        }
    }
}
