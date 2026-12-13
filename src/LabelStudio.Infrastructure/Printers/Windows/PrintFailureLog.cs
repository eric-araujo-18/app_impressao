using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Security;
using System.Xml.Linq;

namespace LabelStudio.Infrastructure.Printers.Windows;

/// <summary>
/// Consulta o registro de eventos de impressão do Windows. Quando a fila não consegue processar um trabalho, ela o apaga
/// como se tivesse terminado; o evento 372 é o único sinal de que os dados nunca chegaram à impressora.
/// </summary>
internal static class PrintFailureLog
{
    private const string LogName = "Microsoft-Windows-PrintService/Admin";
    private const int ProcessingFailedEvent = 372;
    private const string QueueField = "Param3";

    /// <summary>Indica se a fila descartou algum trabalho por erro desde o momento informado.</summary>
    public static bool HasFailure(string queueName, DateTime sinceUtc)
    {
        var since = sinceUtc.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        var query = new EventLogQuery(
            LogName,
            PathType.LogName,
            $"*[System[EventID={ProcessingFailedEvent} and TimeCreated[@SystemTime>='{since}']]]");
        try
        {
            using var reader = new EventLogReader(query);
            while (reader.ReadEvent() is { } record)
            {
                using (record)
                {
                    if (GetQueueName(record) == queueName)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
        catch (Exception exception) when (exception is EventLogException or UnauthorizedAccessException or SecurityException)
        {
            // O registro pode ter sido desativado pelo administrador: sem ele, vale apenas o que a fila informou.
            return false;
        }
    }

    private static string? GetQueueName(EventRecord record) =>
        XDocument.Parse(record.ToXml()).Descendants().FirstOrDefault(element => element.Name.LocalName == QueueField)?.Value;
}
