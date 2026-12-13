using LabelStudio.Domain.Enums;

namespace LabelStudio.Domain.ValueObjects;

/// <summary>Quantidade e disposição das etiquetas impressas em conjunto.</summary>
public sealed record CompositionSettings
{
    public const int MinCount = 1;
    public const int MaxCount = 3;

    public static CompositionSettings Default { get; } = new();

    /// <summary>Quantidade de etiquetas por composição: uma, duas ou três.</summary>
    public int Count { get; init; } = 1;

    public LabelArrangement Arrangement { get; init; } = LabelArrangement.SideBySide;

    /// <summary>Espaço entre etiquetas vizinhas (o gap do rolo), em milímetros.</summary>
    public double SpacingMm { get; init; } = 2;

    /// <summary>Distância da borda do papel do rolo até a primeira etiqueta, em milímetros.</summary>
    public double SideMarginMm { get; init; }

    public StackedFeed StackedFeed { get; init; } = StackedFeed.OneFormPerLabel;

    public ContentMode ContentMode { get; init; } = ContentMode.Repeat;

    /// <summary>Indica se cada etiqueta da composição é enviada como um formulário próprio.</summary>
    public bool UsesOneFormPerLabel =>
        Count > 1 && Arrangement == LabelArrangement.Stacked && StackedFeed == StackedFeed.OneFormPerLabel;
}
