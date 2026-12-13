using LabelStudio.Application.Printing;

namespace LabelStudio.Application.Interfaces.Printing;

/// <summary>Grava em arquivos o que seria enviado à impressora, sem imprimir nada.</summary>
public interface IPrintSimulator
{
    Task<PrintResult> SimulateAsync(PrintPlan plan, NativePrintJob? nativeJob, CancellationToken cancellationToken = default);
}
