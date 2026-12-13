using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.UseCases;

/// <summary>Prepara e imprime a etiqueta de teste pelo mesmo caminho das etiquetas normais.</summary>
public sealed class PrintTestLabelUseCase(IPrinterService printerService)
{
    public PrintPlan CreatePlan(PrinterConfiguration printer, SizeMm labelSize)
    {
        ArgumentNullException.ThrowIfNull(printer);
        var resolution = printerService.GetResolution(printer);
        var document = TestLabelFactory.Create(printer.Name, resolution, labelSize);
        return printerService.CreatePlan(document, printer, PrintOptions.Default);
    }

    public Task<PrintResult> ExecuteAsync(
        PrinterConfiguration printer,
        SizeMm labelSize,
        CancellationToken cancellationToken = default) =>
        printerService.PrintAsync(CreatePlan(printer, labelSize), cancellationToken);
}
