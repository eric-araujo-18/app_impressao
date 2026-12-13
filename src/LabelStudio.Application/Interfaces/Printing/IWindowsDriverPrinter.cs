using LabelStudio.Application.Printing;

namespace LabelStudio.Application.Interfaces.Printing;

/// <summary>Características informadas pelo driver instalado no Windows.</summary>
/// <param name="Dpi">Resolução horizontal do driver.</param>
/// <param name="PrintableWidthMm">Largura imprimível na página padrão; nulo quando o driver não informa.</param>
public sealed record WindowsDriverInfo(int Dpi, double? PrintableWidthMm);

/// <summary>Imprime pelo driver do Windows, na resolução dele.</summary>
public interface IWindowsDriverPrinter
{
    /// <summary>Consulta o driver; nulo quando a fila não existe ou o driver não responde.</summary>
    WindowsDriverInfo? GetInfo(string queueName);

    Task<PrintResult> PrintAsync(PrintPlan plan, CancellationToken cancellationToken = default);
}
