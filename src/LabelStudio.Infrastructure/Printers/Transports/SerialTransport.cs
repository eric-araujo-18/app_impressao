using System.IO.Ports;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Infrastructure.Printers.Transports;

/// <summary>Envia comandos por porta serial: 8 bits, sem paridade, 1 bit de parada e controle de fluxo XON/XOFF.</summary>
public sealed class SerialTransport : IPrintTransport
{
    private const int ChunkSize = 512;

    /// <summary>Cada byte ocupa 10 bits na linha: início, 8 de dados e parada.</summary>
    private const int BitsPerByte = 10;

    private static readonly TimeSpan ExtraWriteTime = TimeSpan.FromSeconds(30);

    public PrinterConnectionKind Kind => PrinterConnectionKind.Serial;

    public bool CanReceive => true;

    public Task<PrintResult> SendAsync(
        PrinterConfiguration printer,
        string jobName,
        ReadOnlyMemory<byte> data,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(printer);
        return Task.Run(
            () =>
            {
                Execute(printer, port => Write(port, data, cancellationToken));
                return new PrintResult(
                    PrintOutcome.SentToDevice,
                    "Dados enviados pela porta serial. Confira se as etiquetas saíram corretamente.",
                    printer.SerialPortName);
            },
            cancellationToken);
    }

    public Task<byte[]> QueryAsync(
        PrinterConfiguration printer,
        ReadOnlyMemory<byte> command,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(printer);
        return Task.Run(
            () =>
            {
                var reply = Array.Empty<byte>();
                Execute(printer, port =>
                {
                    port.DiscardInBuffer();
                    Write(port, command, cancellationToken);
                    reply = Read(port, timeout);
                });
                return reply;
            },
            cancellationToken);
    }

    private static void Execute(PrinterConfiguration printer, Action<SerialPort> action)
    {
        try
        {
            using var port = new SerialPort(printer.SerialPortName, printer.SerialBaudRate, Parity.None, 8, StopBits.One)
            {
                Handshake = Handshake.XOnXOff,
                DtrEnable = true,
                RtsEnable = true,
            };
            port.Open();
            action(port);
        }
        catch (TimeoutException exception)
        {
            throw new PrinterCommunicationException(
                $"A impressora parou de receber dados em {printer.SerialPortName}. Confira o cabo, a velocidade e se há etiquetas.",
                exception);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            throw new PrinterCommunicationException(
                $"Não foi possível usar a porta {printer.SerialPortName}. Confira se ela existe e se outro programa não a está usando.",
                exception);
        }
    }

    private static void Write(SerialPort port, ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        var expected = TimeSpan.FromSeconds((double)ChunkSize * BitsPerByte / port.BaudRate);
        port.WriteTimeout = (int)(expected + ExtraWriteTime).TotalMilliseconds;
        var buffer = data.ToArray();
        for (var offset = 0; offset < buffer.Length; offset += ChunkSize)
        {
            cancellationToken.ThrowIfCancellationRequested();
            port.Write(buffer, offset, Math.Min(ChunkSize, buffer.Length - offset));
        }

        // Fechar a porta descartaria o que ainda não saiu do buffer.
        var deadline = DateTime.UtcNow + ExtraWriteTime;
        while (port.BytesToWrite > 0)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException();
            }

            Thread.Sleep(20);
        }
    }

    private static byte[] Read(SerialPort port, TimeSpan timeout)
    {
        const byte CarriageReturn = 0x0D;
        var reply = new List<byte>();
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline && !(reply.Count > 0 && reply[^1] == CarriageReturn))
        {
            if (port.BytesToRead > 0)
            {
                reply.Add((byte)port.ReadByte());
            }
            else
            {
                Thread.Sleep(10);
            }
        }

        return [.. reply];
    }
}
