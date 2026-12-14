using LabelStudio.Application.Printing;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Printing;

namespace LabelStudio.Application.Interfaces.Printing;

/// <summary>
/// Modelo de impressora: capacidades e comandos próprios. Para suportar um novo modelo basta implementar esta interface
/// e registrá-la; o editor e as telas não mudam.
/// </summary>
public interface IPrinterModel
{
    PrinterProfile Profile { get; }

    /// <summary>Comando utilitário do modelo na linguagem indicada, ou nulo quando não há um comando documentado.</summary>
    UtilityCommand? GetUtilityCommand(PrinterUtility utility, PrinterLanguage language);

    /// <summary>Interpreta a resposta da consulta de status.</summary>
    PrinterStatusReport ParseStatus(ReadOnlySpan<byte> reply);

    /// <summary>Passos para o usuário quando o recurso precisa ser feito no painel da impressora.</summary>
    string GetManualInstructions(PrinterUtility utility);

    /// <summary>Guia rápido do equipamento: botões, luzes e cuidados. Nulo quando o modelo não oferece um.</summary>
    PrinterGuide? Guide => null;
}

/// <summary>Catálogo dos modelos disponíveis.</summary>
public interface IPrinterModelCatalog
{
    IReadOnlyList<IPrinterModel> Models { get; }

    /// <summary>Obtém um modelo; identificadores desconhecidos devolvem o genérico do Windows.</summary>
    IPrinterModel Get(string profileId);

    /// <summary>Reconhece o modelo pelo nome da fila ou do driver; nulo quando não há correspondência.</summary>
    IPrinterModel? Recognize(string queueName, string driverName);
}
