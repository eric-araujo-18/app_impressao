using LabelStudio.Domain.Enums;

namespace LabelStudio.Application.Scenes;

/// <summary>
/// Item já posicionado em pontos da impressora. É a única fonte usada pelo preview, pela imagem e pelos comandos nativos.
/// </summary>
public abstract record SceneItem
{
    /// <summary>Área ocupada na página, depois do giro.</summary>
    public required DotRect Bounds { get; init; }

    /// <summary>Giro do conteúdo, no sentido horário.</summary>
    public LabelOrientation Rotation { get; init; } = LabelOrientation.Normal;

    /// <summary>Elemento do documento que originou o item.</summary>
    public Guid ElementId { get; init; }

    /// <summary>Conteúdo (produto) que originou o item.</summary>
    public int ContentIndex { get; init; }

    /// <summary>Texto de exemplo mostrado apenas no editor; nunca é impresso.</summary>
    public bool IsPlaceholder { get; init; }

    /// <summary>Largura no sentido de leitura.</summary>
    public int LocalWidth => IsSideways ? Bounds.Height : Bounds.Width;

    /// <summary>Altura no sentido de leitura.</summary>
    public int LocalHeight => IsSideways ? Bounds.Width : Bounds.Height;

    private bool IsSideways => Rotation is LabelOrientation.Rotated90 or LabelOrientation.Rotated270;

    /// <summary>Converte uma área relativa ao item, no sentido de leitura, para a página.</summary>
    public DotRect ToPage(DotRect local) => Bounds.MapRotated(local, Rotation);
}

/// <summary>Retângulo totalmente preto.</summary>
public sealed record SceneFill : SceneItem;

/// <summary>Contorno retangular desenhado para dentro da área.</summary>
public sealed record SceneFrame : SceneItem
{
    public required int Thickness { get; init; }

    /// <summary>Os quatro traços do contorno, na página.</summary>
    public IReadOnlyList<DotRect> GetStrokes()
    {
        var thickness = Math.Min(Thickness, Math.Max(1, Math.Min(Bounds.Width, Bounds.Height)));
        var innerHeight = Math.Max(0, Bounds.Height - (2 * thickness));
        return
        [
            Bounds with { Height = thickness },
            new DotRect(Bounds.X, Bounds.Bottom - thickness, Bounds.Width, thickness),
            new DotRect(Bounds.X, Bounds.Y + thickness, thickness, innerHeight),
            new DotRect(Bounds.Right - thickness, Bounds.Y + thickness, thickness, innerHeight),
        ];
    }
}

/// <summary>Fonte já convertida para pontos da impressora.</summary>
public sealed record SceneFont(string Family, bool IsBold, bool IsItalic, double SizeDots, double LetterSpacingDots = 0);

/// <summary>Linha de texto posicionada dentro do item.</summary>
/// <param name="Text">Texto da linha.</param>
/// <param name="X">Início da linha, em pontos, no sentido de leitura.</param>
/// <param name="Baseline">Linha de base, em pontos, a partir do topo do item.</param>
/// <param name="Width">Largura medida, em pontos.</param>
public sealed record SceneTextLine(string Text, double X, double Baseline, double Width);

/// <summary>Bloco de texto com as quebras de linha já resolvidas.</summary>
public sealed record SceneText : SceneItem
{
    public required SceneFont Font { get; init; }

    public required IReadOnlyList<SceneTextLine> Lines { get; init; }

    /// <summary>Texto branco sobre fundo preto.</summary>
    public bool IsInverted { get; init; }

    /// <summary>Corpo efetivo em pontos tipográficos, depois de uma eventual redução automática.</summary>
    public double EffectiveFontSizePt { get; init; }
}

/// <summary>Código de barras com largura de módulo inteira em pontos da impressora.</summary>
public sealed record SceneBarcode : SceneItem
{
    public required BarcodeSymbol Symbol { get; init; }

    /// <summary>Largura do módulo (barra mais fina), em pontos.</summary>
    public required int ModuleDots { get; init; }

    /// <summary>Área das barras dentro do item, sem zonas de silêncio, no sentido de leitura.</summary>
    public required DotRect Bars { get; init; }

    /// <summary>Prolongamentos das barras de guarda de EAN e UPC, no sentido de leitura.</summary>
    public IReadOnlyList<DotRect> GuardExtensions { get; init; } = [];

    public SceneFont? TextFont { get; init; }

    /// <summary>Números legíveis; vazio quando ocultos.</summary>
    public IReadOnlyList<SceneTextLine> TextLines { get; init; } = [];

    /// <summary>Barras pretas dentro do item, no sentido de leitura, incluindo as guardas prolongadas.</summary>
    public IEnumerable<DotRect> GetBlackRects()
    {
        foreach (var (start, length) in Symbol.GetBlackRuns())
        {
            yield return new DotRect(Bars.X + (start * ModuleDots), Bars.Y, length * ModuleDots, Bars.Height);
        }

        foreach (var extension in GuardExtensions)
        {
            yield return extension;
        }
    }
}
