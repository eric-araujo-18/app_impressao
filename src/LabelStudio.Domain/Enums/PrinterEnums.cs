namespace LabelStudio.Domain.Enums;

/// <summary>Linguagem usada para descrever a etiqueta para a impressora.</summary>
public enum PrinterLanguage
{
    /// <summary>Sem linguagem nativa: a imagem é entregue ao driver instalado no Windows.</summary>
    WindowsDriver = 0,
    Zpl = 1,
    Epl = 2,
    Pplb = 3,
    Ppla = 4,
}

/// <summary>Nomes das linguagens como aparecem nos manuais das impressoras.</summary>
public static class PrinterLanguageExtensions
{
    public static string ToDisplayName(this PrinterLanguage language) => language switch
    {
        PrinterLanguage.WindowsDriver => "Driver do Windows",
        PrinterLanguage.Epl => "EPL2",
        _ => language.ToString().ToUpperInvariant(),
    };
}

/// <summary>Caminho físico ou lógico até a impressora.</summary>
public enum PrinterConnectionKind
{
    /// <summary>Fila de impressão instalada no Windows (USB, rede ou compartilhada).</summary>
    WindowsQueue = 0,

    /// <summary>Conexão direta pela rede (porta RAW, normalmente 9100).</summary>
    Tcp = 1,

    /// <summary>Porta serial RS-232.</summary>
    Serial = 2,

    /// <summary>Nada é enviado: o resultado é gravado em arquivo para conferência.</summary>
    Simulation = 3,
}

/// <summary>Como a impressora encontra o início de cada etiqueta.</summary>
public enum MediaSensing
{
    /// <summary>Não envia comando; vale o que estiver configurado na impressora.</summary>
    PrinterDefault = 0,

    /// <summary>Espaço entre etiquetas (sensor transmissivo).</summary>
    Gap = 1,

    /// <summary>Tarja preta no verso (sensor reflexivo).</summary>
    BlackMark = 2,

    /// <summary>Papel contínuo, sem marcação.</summary>
    Continuous = 3,
}

/// <summary>Método de impressão térmica.</summary>
public enum PrintMethod
{
    PrinterDefault = 0,

    /// <summary>Térmica direta, sem ribbon.</summary>
    DirectThermal = 1,

    /// <summary>Transferência térmica, com ribbon.</summary>
    ThermalTransfer = 2,
}

/// <summary>O que a impressora faz ao terminar cada etiqueta.</summary>
public enum PostPrintAction
{
    PrinterDefault = 0,

    /// <summary>Avança até a serrilha para destacar.</summary>
    TearOff = 1,

    /// <summary>Descola a etiqueta do papel (requer o acessório Peel Off).</summary>
    PeelOff = 2,
}

/// <summary>Como o documento é convertido para a linguagem nativa.</summary>
public enum NativeOutputStyle
{
    /// <summary>Códigos de barras e linhas viram comandos nativos; textos são gráficos na resolução exata da cabeça.</summary>
    NativeCommands = 0,

    /// <summary>A etiqueta inteira é enviada como gráfico na resolução exata da cabeça.</summary>
    FullGraphic = 1,
}

/// <summary>Recursos utilitários da impressora, independentes da impressão de etiquetas.</summary>
public enum PrinterUtility
{
    FeedLabel = 0,
    CalibrateSensor = 1,
    QueryStatus = 2,
}

/// <summary>Origem da informação de que um comando ou linguagem funciona em determinado modelo.</summary>
public enum EvidenceLevel
{
    /// <summary>Comando emitido pelo driver oficial do fabricante para o modelo.</summary>
    VendorDriver = 0,

    /// <summary>Descrito em manual, ficha técnica ou biblioteca oficial do fabricante.</summary>
    VendorDocumentation = 1,

    /// <summary>Descrito na referência da linguagem; precisa de confirmação física no modelo.</summary>
    LanguageReference = 2,
}

/// <summary>
/// Resultado conhecido de um envio. Nenhum destes valores afirma que a etiqueta saiu no papel:
/// o programa só sabe até onde os dados comprovadamente chegaram.
/// </summary>
public enum PrintOutcome
{
    /// <summary>Simulação: nada foi enviado a uma impressora.</summary>
    Simulated = 0,

    /// <summary>Aceito pela fila do Windows; ainda não transmitido por completo.</summary>
    Queued = 1,

    /// <summary>A fila do Windows informou que terminou de transmitir os dados.</summary>
    SpoolerCompleted = 2,

    /// <summary>Dados entregues diretamente à impressora pela rede ou serial.</summary>
    SentToDevice = 3,

    /// <summary>A impressora respondeu à consulta de status sem informar erro após o envio.</summary>
    DeviceConfirmed = 4,

    /// <summary>O envio falhou.</summary>
    Failed = 5,
}
