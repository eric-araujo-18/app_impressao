using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Infrastructure.Printers.Windows;

namespace LabelStudio.Infrastructure.Printers.Transports;

/// <summary>Envia comandos nativos por uma fila do Windows e acompanha o trabalho até ele sair da fila.</summary>
public sealed class WindowsQueueTransport : IPrintTransport
{
    public PrinterConnectionKind Kind => PrinterConnectionKind.WindowsQueue;

    public bool CanReceive => false;

    public async Task<PrintResult> SendAsync(
        PrinterConfiguration printer,
        string jobName,
        ReadOnlyMemory<byte> data,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(printer);
        var startedAt = DateTime.UtcNow;
        var jobId = await Task.Run(() => PrintSpooler.SendRaw(printer.QueueName, jobName, data.Span), cancellationToken);
        return await SpoolerJobMonitor.WaitAsync(printer.QueueName, jobId, startedAt, cancellationToken);
    }

    public Task<byte[]> QueryAsync(
        PrinterConfiguration printer,
        ReadOnlyMemory<byte> command,
        TimeSpan timeout,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("A fila do Windows não devolve respostas da impressora.");
}
