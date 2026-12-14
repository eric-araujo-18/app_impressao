using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Printing;
using Microsoft.Extensions.Logging;

namespace LabelStudio.Desktop.Services;

/// <summary>Registra falhas no log e as apresenta ao usuário em linguagem simples, sem detalhes técnicos.</summary>
public sealed class ErrorReporter(NotificationService notifications, ILogger<ErrorReporter> logger)
{
    public void Report(Exception exception, string context = "Falha inesperada na interface.")
    {
        logger.LogError(exception, "{Context}", context);
        notifications.ShowError(Describe(exception));
    }

    internal static string Describe(Exception exception) => exception switch
    {
        DataStoreException or PrinterCommunicationException => exception.Message,
        UnauthorizedAccessException => "Sem permissão para usar esse arquivo ou pasta. Escolha outro local.",
        IOException => "Não foi possível ler ou gravar o arquivo. Verifique se ele está aberto em outro programa e se há espaço em disco.",
        _ => "Não foi possível concluir a ação. Os detalhes foram gravados no registro do aplicativo.",
    };
}
