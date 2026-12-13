using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Services;

/// <summary>Posição de uma etiqueta dentro de uma composição ou formulário.</summary>
/// <param name="Slot">Posição na composição, a partir de zero.</param>
/// <param name="ContentIndex">Índice do conteúdo em <see cref="LabelDocument.Contents"/>; nulo quando a posição fica em branco.</param>
/// <param name="Bounds">Área física da etiqueta, em milímetros.</param>
public sealed record LabelPlacement(int Slot, int? ContentIndex, RectMm Bounds);

/// <summary>Conjunto de etiquetas com tamanho total e posições.</summary>
/// <param name="Size">Tamanho total em milímetros.</param>
/// <param name="CompositionIndex">Composição à qual pertence.</param>
/// <param name="Labels">Etiquetas posicionadas.</param>
public sealed record CompositionLayout(SizeMm Size, int CompositionIndex, IReadOnlyList<LabelPlacement> Labels);

/// <summary>Calcula onde cada etiqueta fica no material, sempre em milímetros.</summary>
public static class CompositionGeometry
{
    /// <summary>Quantidade de composições necessárias para imprimir todos os conteúdos uma vez.</summary>
    public static int CountCompositions(LabelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.Composition.ContentMode == ContentMode.Repeat)
        {
            return 1;
        }

        var count = Math.Max(1, document.Composition.Count);
        return Math.Max(1, (document.Contents.Count + count - 1) / count);
    }

    /// <summary>Tamanho total ocupado pelas etiquetas de uma composição, incluindo espaçamentos e margem lateral do rolo.</summary>
    public static SizeMm GetCompositionSize(LabelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return GetCompositionSize(document.LabelSize, document.Composition);
    }

    /// <inheritdoc cref="GetCompositionSize(LabelDocument)"/>
    public static SizeMm GetCompositionSize(SizeMm label, CompositionSettings composition)
    {
        ArgumentNullException.ThrowIfNull(composition);
        var gaps = composition.SpacingMm * (composition.Count - 1);
        return composition.Arrangement == LabelArrangement.SideBySide
            ? new SizeMm(composition.SideMarginMm + (label.Width * composition.Count) + gaps, label.Height)
            : new SizeMm(composition.SideMarginMm + label.Width, (label.Height * composition.Count) + gaps);
    }

    /// <summary>Tamanho de cada formulário físico enviado à impressora.</summary>
    public static SizeMm GetFormSize(LabelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.Composition.UsesOneFormPerLabel
            ? GetCompositionSize(document.LabelSize, document.Composition with { Count = 1 })
            : GetCompositionSize(document);
    }

    /// <summary>Posiciona todas as etiquetas de uma composição, inclusive as que ficarem em branco.</summary>
    public static CompositionLayout GetComposition(LabelDocument document, int compositionIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentOutOfRangeException.ThrowIfNegative(compositionIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(compositionIndex, CountCompositions(document));

        var composition = document.Composition;
        var label = document.LabelSize;
        var placements = new List<LabelPlacement>(composition.Count);
        for (var slot = 0; slot < composition.Count; slot++)
        {
            var bounds = composition.Arrangement == LabelArrangement.SideBySide
                ? new RectMm(composition.SideMarginMm + (slot * (label.Width + composition.SpacingMm)), 0, label.Width, label.Height)
                : new RectMm(composition.SideMarginMm, slot * (label.Height + composition.SpacingMm), label.Width, label.Height);
            placements.Add(new LabelPlacement(slot, GetContentIndex(document, compositionIndex, slot), bounds));
        }

        return new CompositionLayout(GetCompositionSize(document), compositionIndex, placements);
    }

    /// <summary>
    /// Formulários físicos na ordem de impressão. Etiquetas empilhadas em adesivos separados viram um formulário cada,
    /// para que a impressora sincronize com o gap entre elas; nos demais casos a composição inteira é um formulário.
    /// </summary>
    public static IReadOnlyList<CompositionLayout> GetForms(LabelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var forms = new List<CompositionLayout>();
        for (var index = 0; index < CountCompositions(document); index++)
        {
            var layout = GetComposition(document, index);
            if (!document.Composition.UsesOneFormPerLabel)
            {
                forms.Add(layout);
                continue;
            }

            var formSize = GetFormSize(document);
            forms.AddRange(layout.Labels
                .Where(placement => placement.ContentIndex is not null)
                .Select(placement => new CompositionLayout(
                    formSize,
                    index,
                    [placement with { Bounds = placement.Bounds with { Y = 0 } }])));
        }

        return forms;
    }

    private static int? GetContentIndex(LabelDocument document, int compositionIndex, int slot)
    {
        if (document.Composition.ContentMode == ContentMode.Repeat)
        {
            return document.Contents.Count > 0 ? 0 : null;
        }

        var index = (compositionIndex * document.Composition.Count) + slot;
        return index < document.Contents.Count ? index : null;
    }
}
