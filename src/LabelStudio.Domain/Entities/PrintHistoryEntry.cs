using LabelStudio.Domain.Enums;

namespace LabelStudio.Domain.Entities;

/// <summary>Registro de um envio para impressão, com o resultado que o serviço de impressão pôde comprovar.</summary>
public sealed class PrintHistoryEntry
{
    public int Id { get; set; }

    public DateTime RequestedAtUtc { get; set; }

    public string PrinterName { get; set; } = string.Empty;

    public string PrinterModel { get; set; } = string.Empty;

    public string Connection { get; set; } = string.Empty;

    public PrinterLanguage Language { get; set; }

    public string TemplateName { get; set; } = string.Empty;

    /// <summary>Produtos utilizados, um por linha.</summary>
    public string Products { get; set; } = string.Empty;

    public int LabelsPerComposition { get; set; }

    /// <summary>Quantidade de cópias solicitadas do documento.</summary>
    public int Copies { get; set; }

    public int TotalLabels { get; set; }

    /// <summary>Configurações usadas, em texto legível.</summary>
    public string Settings { get; set; } = string.Empty;

    /// <summary>Documento completo em JSON, para reabrir a etiqueta no editor.</summary>
    public string DocumentJson { get; set; } = string.Empty;

    public PrintOutcome Outcome { get; set; }

    /// <summary>Mensagem do serviço de impressão em linguagem simples.</summary>
    public string ResultMessage { get; set; } = string.Empty;

    /// <summary>Número do trabalho na fila do Windows ou caminho do arquivo de simulação.</summary>
    public string JobReference { get; set; } = string.Empty;
}
