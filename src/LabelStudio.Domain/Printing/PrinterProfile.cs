using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Printing;

/// <summary>Resolução disponível em um modelo e os limites físicos dela.</summary>
/// <param name="Resolution">Resolução da cabeça.</param>
/// <param name="PrintableWidthMm">Largura útil de impressão; nulo quando desconhecida.</param>
/// <param name="MaxPrintLengthMm">Comprimento máximo de um formulário; nulo quando desconhecido.</param>
/// <param name="Note">Observação para o usuário, como "cabeça opcional".</param>
public sealed record ResolutionCapability(
    PrintResolution Resolution,
    double? PrintableWidthMm,
    double? MaxPrintLengthMm,
    string? Note = null);

/// <summary>Linguagem aceita pelo modelo e a origem dessa informação.</summary>
public sealed record LanguageSupport(PrinterLanguage Language, EvidenceLevel Evidence, string Notes);

/// <summary>Faixa de valores inteiros aceita por um ajuste.</summary>
public sealed record ValueRange(int Minimum, int Maximum)
{
    public bool Contains(int value) => value >= Minimum && value <= Maximum;

    /// <summary>Converte proporcionalmente um valor desta faixa para outra.</summary>
    public int ScaleTo(int value, ValueRange target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (Maximum == Minimum)
        {
            return target.Minimum;
        }

        var ratio = (Math.Clamp(value, Minimum, Maximum) - Minimum) / (double)(Maximum - Minimum);
        return target.Minimum + (int)Math.Round(ratio * (target.Maximum - target.Minimum), MidpointRounding.AwayFromZero);
    }
}

/// <summary>Faixa de medidas em milímetros; limites nulos são desconhecidos.</summary>
public sealed record LengthRange(double? Minimum, double? Maximum);

/// <summary>
/// Capacidades de um modelo de impressora. O editor e as validações usam apenas estes dados, de modo que
/// um novo modelo pode ser acrescentado sem alterar nenhuma tela.
/// </summary>
public sealed record PrinterProfile
{
    public required string Id { get; init; }

    public required string DisplayName { get; init; }

    public required string Manufacturer { get; init; }

    /// <summary>Resumo exibido na tela de impressoras.</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>Linguagens em ordem de preferência; a primeira é a recomendada.</summary>
    public required IReadOnlyList<LanguageSupport> Languages { get; init; }

    public required IReadOnlyList<ResolutionCapability> Resolutions { get; init; }

    /// <summary>Largura aceita para o material (papel do rolo).</summary>
    public LengthRange MediaWidthMm { get; init; } = new(null, null);

    /// <summary>Altura aceita para cada etiqueta.</summary>
    public LengthRange LabelHeightMm { get; init; } = new(null, null);

    /// <summary>Altura aceita com o acessório Peel Off; nulo quando o modelo não oferece o recurso.</summary>
    public LengthRange? PeelOffHeightMm { get; init; }

    /// <summary>
    /// O papel encosta na lateral esquerda do mecanismo. Quando falso, o papel é centralizado sob a cabeça, como na maioria
    /// das impressoras de mesa da Zebra.
    /// </summary>
    public bool IsMediaLeftAligned { get; init; }

    /// <summary>Velocidades suportadas em pol./s; vazio quando o ajuste não é oferecido.</summary>
    public IReadOnlyList<int> SpeedsIps { get; init; } = [];

    /// <summary>Densidade suportada; nulo quando o ajuste não é oferecido.</summary>
    public ValueRange? Darkness { get; init; }

    /// <summary>Maior ajuste da posição de destaque, em milímetros; nulo quando não é oferecido.</summary>
    public double? MaxTearOffAdjustMm { get; init; }

    public bool SupportsSensorSelection { get; init; }

    public bool SupportsMethodSelection { get; init; }

    /// <summary>Permite ao usuário informar a largura útil (modelos genéricos).</summary>
    public bool AllowsPrintableWidthOverride { get; init; }

    /// <summary>Trechos de nomes de driver ou fila que identificam o modelo.</summary>
    public IReadOnlyList<string> DriverNameHints { get; init; } = [];

    public LanguageSupport PreferredLanguage => Languages[0];

    public LanguageSupport? FindLanguage(PrinterLanguage language) =>
        Languages.FirstOrDefault(support => support.Language == language);

    public ResolutionCapability? FindResolution(int dpi) =>
        Resolutions.FirstOrDefault(capability => capability.Resolution.Dpi == dpi);

    public override string ToString() => DisplayName;
}
