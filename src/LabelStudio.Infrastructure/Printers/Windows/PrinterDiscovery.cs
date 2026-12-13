using System.IO.Ports;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Infrastructure.Printers.Generic;

namespace LabelStudio.Infrastructure.Printers.Windows;

/// <inheritdoc cref="IPrinterDiscovery"/>
public sealed class PrinterDiscovery(IPrinterModelCatalog catalog) : IPrinterDiscovery
{
    public Task<IReadOnlyList<DiscoveredPrinter>> FindQueuesAsync(CancellationToken cancellationToken = default) =>
        Task.Run<IReadOnlyList<DiscoveredPrinter>>(
            () =>
            {
                var defaultQueue = PrintSpooler.GetDefaultQueueName();
                return
                [
                    .. PrintSpooler.GetQueues()
                        .Select(queue => ToDiscovered(queue, defaultQueue))
                        .OrderByDescending(printer => printer.IsKnownModel)
                        .ThenBy(printer => printer.QueueName, StringComparer.CurrentCultureIgnoreCase),
                ];
            },
            cancellationToken);

    public IReadOnlyList<string> GetSerialPorts() =>
        [.. SerialPort.GetPortNames().Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name.Length).ThenBy(name => name, StringComparer.Ordinal)];

    public Task<PrinterStatusReport> GetQueueStatusAsync(string queueName, CancellationToken cancellationToken = default) =>
        Task.Run(
            () =>
            {
                var queue = PrintSpooler.GetQueue(queueName);
                var problems = SpoolerStatusText.DescribeProblems(queue.Status);
                var condition = problems.Count == 0 ? "sem avisos" : string.Join(", ", problems);
                var jobs = queue.JobCount switch
                {
                    0 => "nenhum trabalho aguardando",
                    1 => "1 trabalho aguardando",
                    var count => $"{count} trabalhos aguardando",
                };
                return new PrinterStatusReport(true, problems.Count > 0, $"Fila do Windows: {condition}; {jobs}.");
            },
            cancellationToken);

    private DiscoveredPrinter ToDiscovered(SpoolerQueue queue, string? defaultQueue)
    {
        var model = catalog.Recognize(queue.Name, queue.DriverName);
        return new DiscoveredPrinter(
            queue.Name,
            queue.DriverName,
            queue.PortName,
            string.Equals(queue.Name, defaultQueue, StringComparison.OrdinalIgnoreCase),
            queue.Status.HasFlag(QueueStatus.Offline),
            model?.Profile.Id ?? GenericPrinterModel.WindowsProfileId,
            model is not null);
    }
}
