using LabelStudio.Domain.Enums;

namespace LabelStudio.Application.Printing;

/// <summary>Resposta de uma consulta de status.</summary>
/// <param name="IsRecognized">Indica se a resposta segue o formato documentado.</param>
/// <param name="HasProblem">Verdadeiro quando a impressora informou alguma condição que impede a impressão.</param>
/// <param name="Description">Resumo para o usuário.</param>
public sealed record PrinterStatusReport(bool IsRecognized, bool HasProblem, string Description);

/// <summary>Comando utilitário de um modelo, com a origem da informação.</summary>
/// <param name="Data">Bytes do comando.</param>
/// <param name="ExpectsReply">Indica que a impressora responde ao comando.</param>
/// <param name="Evidence">De onde veio o comando.</param>
/// <param name="Notes">Orientação ao usuário.</param>
public sealed record UtilityCommand(byte[] Data, bool ExpectsReply, EvidenceLevel Evidence, string Notes);

/// <summary>Resultado de um recurso utilitário.</summary>
public sealed record UtilityResult(bool Succeeded, string Message, PrinterStatusReport? Status = null);

/// <summary>Fila de impressão encontrada no Windows.</summary>
/// <param name="QueueName">Nome da fila.</param>
/// <param name="DriverName">Driver usado.</param>
/// <param name="PortName">Porta, como USB001 ou um endereço IP.</param>
/// <param name="IsSystemDefault">Impressora padrão do Windows.</param>
/// <param name="IsOffline">O Windows informa que ela está fora de linha.</param>
/// <param name="SuggestedProfileId">Modelo reconhecido pelo nome, ou o genérico do Windows.</param>
/// <param name="IsKnownModel">Verdadeiro quando o nome identifica um modelo do catálogo.</param>
public sealed record DiscoveredPrinter(
    string QueueName,
    string DriverName,
    string PortName,
    bool IsSystemDefault,
    bool IsOffline,
    string SuggestedProfileId,
    bool IsKnownModel);
