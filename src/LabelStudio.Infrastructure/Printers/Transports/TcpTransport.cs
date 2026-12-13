using System.Net.Sockets;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Infrastructure.Printers.Transports;

/// <summary>Envia comandos diretamente pela rede, na porta RAW da impressora (normalmente 9100).</summary>
public sealed class TcpTransport : IPrintTransport
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Tempo máximo sem progresso ao escrever; impressoras ocupadas seguram a conexão enquanto imprimem.</summary>
    private static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(60);

    public PrinterConnectionKind Kind => PrinterConnectionKind.Tcp;

    public bool CanReceive => true;

    public async Task<PrintResult> SendAsync(
        PrinterConfiguration printer,
        string jobName,
        ReadOnlyMemory<byte> data,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(printer);
        using var client = await ConnectAsync(printer, cancellationToken);
        await WriteAsync(client, printer, data, cancellationToken);

        // Avisa o fim dos dados e espera a entrega do que ainda estiver no buffer antes de fechar.
        client.LingerState = new LingerOption(enable: true, seconds: 10);
        client.Client.Shutdown(SocketShutdown.Send);
        await Task.Run(client.Close, cancellationToken);
        return new PrintResult(
            PrintOutcome.SentToDevice,
            "Dados enviados diretamente à impressora pela rede. Confira se as etiquetas saíram corretamente.",
            $"{printer.Host}:{printer.TcpPort}");
    }

    public async Task<byte[]> QueryAsync(
        PrinterConfiguration printer,
        ReadOnlyMemory<byte> command,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(printer);
        using var client = await ConnectAsync(printer, cancellationToken);
        await WriteAsync(client, printer, command, cancellationToken);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        var buffer = new byte[256];
        try
        {
            var count = await client.GetStream().ReadAsync(buffer, limit.Token);
            return buffer[..count];
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return [];
        }
        catch (IOException)
        {
            return [];
        }
    }

    private static async Task<TcpClient> ConnectAsync(PrinterConfiguration printer, CancellationToken cancellationToken)
    {
        var client = new TcpClient { NoDelay = true };
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(ConnectTimeout);
        try
        {
            await client.ConnectAsync(printer.Host, printer.TcpPort, limit.Token);
            return client;
        }
        catch (Exception exception) when (exception is SocketException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            client.Dispose();
            throw new PrinterCommunicationException(
                $"A impressora não respondeu em {printer.Host}:{printer.TcpPort}. Confira se ela está ligada, conectada à rede e com esse endereço.",
                exception);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private static async Task WriteAsync(
        TcpClient client,
        PrinterConfiguration printer,
        ReadOnlyMemory<byte> data,
        CancellationToken cancellationToken)
    {
        const int ChunkSize = 32 * 1024;
        try
        {
            var stream = client.GetStream();
            for (var offset = 0; offset < data.Length; offset += ChunkSize)
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                limit.CancelAfter(WriteTimeout);
                await stream.WriteAsync(data.Slice(offset, Math.Min(ChunkSize, data.Length - offset)), limit.Token);
            }
        }
        catch (Exception exception) when (exception is IOException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new PrinterCommunicationException(
                $"A conexão com {printer.Host} caiu durante o envio. Parte das etiquetas pode ter sido impressa.",
                exception);
        }
    }
}
