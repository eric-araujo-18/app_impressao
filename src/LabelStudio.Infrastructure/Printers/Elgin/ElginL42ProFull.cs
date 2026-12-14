using System.Text;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Printing;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Infrastructure.Printers.Elgin;

/// <summary>
/// Elgin L42 Pro Full. Medidas e ajustes vêm da ficha técnica e do manual do usuário (rev. abril/2022) e do driver oficial
/// para Linux v1.0.1; a origem de cada comando está descrita em <c>docs/elgin-l42-pro-full.md</c>.
/// </summary>
public sealed class ElginL42ProFull : IPrinterModel
{
    public const string ProfileId = "elgin-l42-pro-full";

    /// <summary>PPLA: &lt;STX&gt;F avança uma etiqueta. A biblioteca da Elgin envia dois CR para esta linha de impressoras.</summary>
    private static readonly byte[] FeedCommand = [0x02, (byte)'F', 0x0D, 0x0D];

    /// <summary>PPLA: &lt;SOH&gt;A devolve oito letras Y ou N com a situação da impressora.</summary>
    private static readonly byte[] StatusCommand = [0x01, (byte)'A'];

    /// <summary>Condições na ordem em que aparecem na resposta de status, com a indicação de que impedem a impressão.</summary>
    private static readonly (string Description, bool IsProblem)[] StatusFlags =
    [
        ("processando comandos", false),
        ("sem etiquetas", true),
        ("sem ribbon", true),
        ("imprimindo um lote", false),
        ("imprimindo", false),
        ("em pausa", true),
        ("etiqueta aguardando retirada", false),
    ];

    public PrinterProfile Profile { get; } = new()
    {
        Id = ProfileId,
        DisplayName = "Elgin L42 Pro Full",
        Manufacturer = "Elgin",
        Description = "Térmica direta e transferência térmica, até 108 mm de largura, USB, serial e rede.",
        Languages =
        [
            new(PrinterLanguage.Zpl, EvidenceLevel.VendorDriver, "Recomendada. É a linguagem que o driver oficial da Elgin para Linux envia a este modelo."),
            new(PrinterLanguage.WindowsDriver, EvidenceLevel.VendorDriver, "Usa o driver da Elgin instalado no Windows. Alternativa quando a impressão direta não for possível."),
            new(PrinterLanguage.Epl, EvidenceLevel.LanguageReference, "Emulação declarada pelo fabricante. Comandos conforme a referência EPL2; confirme com a etiqueta de teste."),
            new(PrinterLanguage.Pplb, EvidenceLevel.LanguageReference, "Emulação declarada pelo fabricante. Comandos conforme a referência PPLB; confirme com a etiqueta de teste."),
            new(PrinterLanguage.Ppla, EvidenceLevel.VendorDocumentation, "Limitada: usa as fontes internas da impressora, sem negrito, giro ou fontes do Windows."),
        ],
        Resolutions =
        [
            new(PrintResolution.Dpi203, PrintableWidthMm: 108, MaxPrintLengthMm: 2286, "Padrão de fábrica"),
            new(PrintResolution.Dpi300, PrintableWidthMm: 106, MaxPrintLengthMm: 1524, "Somente com a cabeça opcional de 300 dpi"),
        ],
        MediaWidthMm = new LengthRange(20, 111),
        LabelHeightMm = new LengthRange(8, 2000),
        PeelOffHeightMm = new LengthRange(30, 200),
        IsMediaLeftAligned = true,
        SpeedsIps = [2, 3, 4],
        Darkness = new ValueRange(0, 30),
        MaxTearOffAdjustMm = 15,
        SupportsSensorSelection = true,
        SupportsMethodSelection = true,
        DriverNameHints = ["L42PROFULL", "L42PRO"],
    };

    public PrinterGuide? Guide { get; } = ElginL42ProFullGuide.Create();

    public UtilityCommand? GetUtilityCommand(PrinterUtility utility, PrinterLanguage language) => utility switch
    {
        PrinterUtility.FeedLabel => new UtilityCommand(
            FeedCommand,
            ExpectsReply: false,
            EvidenceLevel.VendorDocumentation,
            "Comando de avanço enviado. A impressora deve avançar uma etiqueta."),
        PrinterUtility.CalibrateSensor when language == PrinterLanguage.Zpl => new UtilityCommand(
            Encoding.ASCII.GetBytes("~JC\r\n"),
            ExpectsReply: false,
            EvidenceLevel.LanguageReference,
            "Comando de calibração enviado. A impressora deve avançar algumas etiquetas. Se ela não reagir, use o botão FEED: "
                + CalibrationSteps),
        PrinterUtility.CalibrateSensor when language is PrinterLanguage.Epl or PrinterLanguage.Pplb => new UtilityCommand(
            Encoding.ASCII.GetBytes("\nxa\n"),
            ExpectsReply: false,
            EvidenceLevel.LanguageReference,
            "Comando de calibração enviado. A impressora deve avançar algumas etiquetas. Se ela não reagir, use o botão FEED: "
                + CalibrationSteps),
        PrinterUtility.QueryStatus => new UtilityCommand(
            StatusCommand,
            ExpectsReply: true,
            EvidenceLevel.VendorDocumentation,
            "Consulta de status enviada."),
        _ => null,
    };

    public PrinterStatusReport ParseStatus(ReadOnlySpan<byte> reply)
    {
        var flags = Encoding.ASCII.GetString(reply).Trim();
        if (flags.Length < StatusFlags.Length || flags.Any(flag => flag is not ('Y' or 'N')))
        {
            return new PrinterStatusReport(false, false, "A impressora respondeu em um formato desconhecido.");
        }

        var active = StatusFlags.Where((_, index) => flags[index] == 'Y').ToList();
        var problems = active.Where(flag => flag.IsProblem).Select(flag => flag.Description).ToList();
        return problems.Count > 0
            ? new PrinterStatusReport(true, true, $"A impressora informou: {string.Join(", ", problems)}.")
            : new PrinterStatusReport(
                true,
                false,
                active.Count > 0 ? $"Impressora em funcionamento: {string.Join(", ", active.Select(flag => flag.Description))}." : "Impressora pronta.");
    }

    public string GetManualInstructions(PrinterUtility utility) => utility switch
    {
        PrinterUtility.FeedLabel => "Para avançar uma etiqueta, pressione o botão FEED da impressora.",
        PrinterUtility.CalibrateSensor => "Para calibrar no painel: " + CalibrationSteps,
        PrinterUtility.QueryStatus =>
            "A consulta de status exige conexão por rede ou serial. Observe o painel: luz verde acesa indica impressora pronta.",
        _ => string.Empty,
    };

    private const string CalibrationSteps =
        "segure FEED, solte depois de duas piscadas verdes e aguarde as luzes ETIQUETA e RIBBON piscarem rapidamente.";
}
