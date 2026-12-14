using LabelStudio.Domain.Enums;

namespace LabelStudio.Domain.Entities;

/// <summary>Impressora configurada pelo usuário: modelo, conexão, ajustes de impressão e calibração.</summary>
public sealed class PrinterConfiguration
{
    public const int NameMaxLength = 80;

    /// <summary>Maior deslocamento de calibração aceito. Acima disso o problema é de material, não de ajuste fino.</summary>
    public const double MaxOffsetMm = 15;

    /// <summary>Gap mais comum nos rolos; também é o padrão de fábrica da linguagem EPL2 (24 pontos a 203 dpi).</summary>
    public const double DefaultMediaGapMm = 3;

    public const double MaxMediaGapMm = 30;

    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>Identificador do modelo no catálogo, por exemplo <c>elgin-l42-pro-full</c>.</summary>
    public string ProfileId { get; set; } = string.Empty;

    // Conexão

    public PrinterConnectionKind ConnectionKind { get; set; } = PrinterConnectionKind.WindowsQueue;

    /// <summary>Nome da fila de impressão do Windows.</summary>
    public string QueueName { get; set; } = string.Empty;

    public string Host { get; set; } = string.Empty;

    public int TcpPort { get; set; } = 9100;

    public string SerialPortName { get; set; } = string.Empty;

    public int SerialBaudRate { get; set; } = 9600;

    // Saída

    public PrinterLanguage Language { get; set; } = PrinterLanguage.Zpl;

    public NativeOutputStyle OutputStyle { get; set; } = NativeOutputStyle.NativeCommands;

    public int Dpi { get; set; } = 203;

    /// <summary>Largura útil informada pelo usuário para modelos genéricos; nulo usa a do modelo.</summary>
    public double? PrintableWidthOverrideMm { get; set; }

    /// <summary>Velocidade em pol./s; nulo mantém a configuração da impressora.</summary>
    public int? SpeedIps { get; set; }

    /// <summary>Densidade (escurecimento); nulo mantém a configuração da impressora.</summary>
    public int? Darkness { get; set; }

    public MediaSensing Sensing { get; set; } = MediaSensing.PrinterDefault;

    /// <summary>Distância entre as linhas de etiquetas do rolo (gap ou tarja preta), em milímetros.</summary>
    public double MediaGapMm { get; set; } = DefaultMediaGapMm;

    public PrintMethod Method { get; set; } = PrintMethod.PrinterDefault;

    public PostPrintAction PostPrint { get; set; } = PostPrintAction.PrinterDefault;

    /// <summary>Ajuste da posição de destaque (avanço após imprimir), em milímetros; nulo mantém o da impressora.</summary>
    public double? TearOffAdjustMm { get; set; }

    // Calibração

    /// <summary>Correção horizontal: positivo desloca a impressão para a direita.</summary>
    public double OffsetXMm { get; set; }

    /// <summary>Correção vertical: positivo desloca a impressão no sentido do avanço, para baixo.</summary>
    public double OffsetYMm { get; set; }

    /// <summary>
    /// Consulta o status da impressora depois do envio. Só funciona em conexões bidirecionais (rede e serial) e
    /// fica desligado por padrão porque depende do firmware instalado.
    /// </summary>
    public bool QueryStatusAfterPrint { get; set; }

    public bool IsDefault { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public bool IsSimulation => ConnectionKind == PrinterConnectionKind.Simulation;

    /// <summary>Descrição curta do destino, para listas e histórico.</summary>
    public string DescribeConnection() => ConnectionKind switch
    {
        PrinterConnectionKind.WindowsQueue => $"Windows: {QueueName}",
        PrinterConnectionKind.Tcp => $"Rede: {Host}:{TcpPort}",
        PrinterConnectionKind.Serial => $"Serial: {SerialPortName} ({SerialBaudRate} bps)",
        PrinterConnectionKind.Simulation => "Simulação em arquivo",
        _ => ConnectionKind.ToString(),
    };

    public PrinterConfiguration Clone() => (PrinterConfiguration)MemberwiseClone();

    public override string ToString() => Name;
}
