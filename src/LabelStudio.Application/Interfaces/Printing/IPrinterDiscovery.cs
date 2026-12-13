using LabelStudio.Application.Printing;

namespace LabelStudio.Application.Interfaces.Printing;

/// <summary>Localiza impressoras e portas disponíveis no computador.</summary>
public interface IPrinterDiscovery
{
    Task<IReadOnlyList<DiscoveredPrinter>> FindQueuesAsync(CancellationToken cancellationToken = default);

    IReadOnlyList<string> GetSerialPorts();

    /// <summary>Situação de uma fila segundo o Windows. Não é uma resposta da impressora: muitos drivers não a atualizam.</summary>
    Task<PrinterStatusReport> GetQueueStatusAsync(string queueName, CancellationToken cancellationToken = default);
}
