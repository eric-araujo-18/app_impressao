using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Domain.ValueObjects;

/// <summary>
/// Documento central da etiqueta: dimensões, elementos, composição e conteúdo.
/// Preview, imagem e comandos da impressora são sempre gerados a partir desta mesma definição.
/// </summary>
public sealed record LabelDocument
{
    public string Name { get; init; } = string.Empty;

    /// <summary>Tamanho físico de uma etiqueta: largura na direção da cabeça de impressão, altura no avanço do papel.</summary>
    public SizeMm LabelSize { get; init; } = new(50, 30);

    /// <summary>Margens internas, no sentido de leitura da etiqueta.</summary>
    public Margins Margins { get; init; } = Margins.Uniform(1.5);

    public LabelOrientation Orientation { get; init; } = LabelOrientation.Normal;

    public CompositionSettings Composition { get; init; } = CompositionSettings.Default;

    public IReadOnlyList<LabelElement> Elements { get; init; } = [];

    /// <summary>
    /// Conteúdo das etiquetas. No modo repetido usa-se apenas o primeiro; no modo individual cada item preenche uma
    /// posição, e itens além da quantidade por composição geram novas composições.
    /// </summary>
    public IReadOnlyList<LabelContent> Contents { get; init; } = [LabelContent.Empty];

    /// <summary>Tamanho no sentido de leitura: igual ao físico, ou com os lados trocados quando o conteúdo é girado.</summary>
    public SizeMm DesignSize =>
        Orientation is LabelOrientation.Rotated90 or LabelOrientation.Rotated270 ? LabelSize.Swap() : LabelSize;

    /// <summary>Etiquetas efetivamente impressas a cada cópia do documento.</summary>
    public int LabelsPerCopy =>
        Composition.ContentMode == ContentMode.Repeat ? Composition.Count : Math.Max(1, Contents.Count);

    /// <summary>Cópia independente: alterar os elementos dela não afeta o original.</summary>
    public LabelDocument DeepClone() => this with
    {
        Elements = [.. Elements.Select(element => element.Clone())],
        Contents = [.. Contents],
    };
}
