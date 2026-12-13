using System.ComponentModel;
using System.Runtime.InteropServices;
using LabelStudio.Application.Interfaces.Printing;

namespace LabelStudio.Infrastructure.Printers.Windows;

/// <summary>Fila de impressão instalada.</summary>
internal sealed record SpoolerQueue(string Name, string DriverName, string PortName, QueueStatus Status, int JobCount);

/// <summary>Acesso ao spooler do Windows: lista filas, envia dados brutos e acompanha trabalhos.</summary>
internal static unsafe class PrintSpooler
{
    private const int ChunkSize = 64 * 1024;

    public static IReadOnlyList<SpoolerQueue> GetQueues()
    {
        const uint Flags = SpoolerNative.EnumLocal | SpoolerNative.EnumConnections;
        SpoolerNative.EnumPrinters(Flags, 0, 2, null, 0, out var size, out _);
        if (size == 0)
        {
            return [];
        }

        var buffer = new byte[size];
        fixed (byte* pointer = buffer)
        {
            if (!SpoolerNative.EnumPrinters(Flags, 0, 2, pointer, size, out _, out var count))
            {
                throw CreateException("Não foi possível listar as impressoras do Windows.");
            }

            var queues = new List<SpoolerQueue>(count);
            var items = (SpoolerNative.PrinterInfo*)pointer;
            for (var index = 0; index < count; index++)
            {
                queues.Add(ToQueue(items[index]));
            }

            return queues;
        }
    }

    public static string? GetDefaultQueueName()
    {
        var size = 0;
        SpoolerNative.GetDefaultPrinter(null, ref size);
        if (size <= 0)
        {
            return null;
        }

        var buffer = new char[size];
        fixed (char* pointer = buffer)
        {
            return SpoolerNative.GetDefaultPrinter(pointer, ref size) ? new string(pointer) : null;
        }
    }

    /// <summary>Situação atual de uma fila.</summary>
    public static SpoolerQueue GetQueue(string queueName)
    {
        using var printer = Open(queueName);
        SpoolerNative.GetPrinter(printer, 2, null, 0, out var size);
        var buffer = new byte[Math.Max(size, sizeof(SpoolerNative.PrinterInfo))];
        fixed (byte* pointer = buffer)
        {
            return SpoolerNative.GetPrinter(printer, 2, pointer, buffer.Length, out _)
                ? ToQueue(*(SpoolerNative.PrinterInfo*)pointer)
                : throw CreateException($"Não foi possível consultar a impressora \"{queueName}\".");
        }
    }

    /// <summary>Envia bytes sem passar pela conversão do driver e devolve o número do trabalho.</summary>
    /// <param name="queueName">Nome da fila.</param>
    /// <param name="documentName">Nome mostrado na fila.</param>
    /// <param name="data">Comandos na linguagem da impressora.</param>
    /// <param name="outputFile">Arquivo que recebe os dados no lugar da porta; usado nos testes automatizados.</param>
    public static int SendRaw(string queueName, string documentName, ReadOnlySpan<byte> data, string? outputFile = null)
    {
        using var printer = Open(queueName);
        var jobId = StartDocument(printer, documentName, outputFile, "RAW");
        if (jobId == 0 && Marshal.GetLastPInvokeError() == SpoolerNative.ErrorInvalidDatatype)
        {
            // Drivers da geração v4 recebem dados brutos pelo tipo XPS_PASS.
            jobId = StartDocument(printer, documentName, outputFile, "XPS_PASS");
        }

        if (jobId == 0)
        {
            throw CreateException($"A fila \"{queueName}\" não aceitou a impressão.");
        }

        try
        {
            if (!SpoolerNative.StartPagePrinter(printer))
            {
                throw CreateException("A fila do Windows recusou a página.");
            }

            Write(printer, data);
            if (!SpoolerNative.EndPagePrinter(printer) || !SpoolerNative.EndDocPrinter(printer))
            {
                throw CreateException("A fila do Windows não concluiu o trabalho.");
            }
        }
        catch (PrinterCommunicationException)
        {
            SpoolerNative.AbortPrinter(printer);
            throw;
        }

        return jobId;
    }

    /// <summary>Situação de um trabalho; nulo quando ele já saiu da fila.</summary>
    public static JobStatus? GetJobStatus(string queueName, int jobId)
    {
        using var printer = Open(queueName);
        SpoolerNative.GetJob(printer, jobId, 1, null, 0, out var size);
        if (size == 0)
        {
            return null;
        }

        // A descrição do trabalho pode crescer entre as duas chamadas: reserva-se uma folga.
        var buffer = new byte[size + 512];
        fixed (byte* pointer = buffer)
        {
            return SpoolerNative.GetJob(printer, jobId, 1, pointer, buffer.Length, out _)
                ? (JobStatus)((SpoolerNative.JobInfo*)pointer)->Status
                : null;
        }
    }

    private static SafePrinterHandle Open(string queueName)
    {
        if (SpoolerNative.OpenPrinter(queueName, out var printer, 0))
        {
            return printer;
        }

        var message = Marshal.GetLastPInvokeError() == SpoolerNative.ErrorInvalidPrinterName
            ? $"A impressora \"{queueName}\" não foi encontrada no Windows. Confira se ela está instalada."
            : $"Não foi possível acessar a impressora \"{queueName}\".";
        throw CreateException(message);
    }

    private static int StartDocument(SafePrinterHandle printer, string documentName, string? outputFile, string dataType)
    {
        fixed (char* name = documentName)
        fixed (char* file = outputFile)
        fixed (char* type = dataType)
        {
            var info = new SpoolerNative.DocInfo { DocumentName = name, OutputFile = file, DataType = type };
            return SpoolerNative.StartDocPrinter(printer, 1, in info);
        }
    }

    private static void Write(SafePrinterHandle printer, ReadOnlySpan<byte> data)
    {
        fixed (byte* pointer = data)
        {
            var offset = 0;
            while (offset < data.Length)
            {
                var count = Math.Min(ChunkSize, data.Length - offset);
                if (!SpoolerNative.WritePrinter(printer, pointer + offset, count, out var written) || written <= 0)
                {
                    throw CreateException("Os dados não puderam ser gravados na fila do Windows.");
                }

                offset += written;
            }
        }
    }

    private static SpoolerQueue ToQueue(in SpoolerNative.PrinterInfo info)
    {
        var status = (QueueStatus)info.Status;
        if ((info.Attributes & SpoolerNative.AttributeWorkOffline) != 0)
        {
            status |= QueueStatus.Offline;
        }

        return new SpoolerQueue(ToText(info.PrinterName), ToText(info.DriverName), ToText(info.PortName), status, (int)info.JobCount);
    }

    private static string ToText(char* text) => text is null ? string.Empty : new string(text);

    private static PrinterCommunicationException CreateException(string message) =>
        new(message, new Win32Exception(Marshal.GetLastPInvokeError()));
}
