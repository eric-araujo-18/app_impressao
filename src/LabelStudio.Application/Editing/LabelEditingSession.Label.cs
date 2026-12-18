using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Editing;

/// <summary>Dimensões, orientação, composição e conteúdo das etiquetas.</summary>
public sealed partial class LabelEditingSession
{
    /// <summary>Maior parte da etiqueta que as margens podem ocupar quando ela diminui.</summary>
    private const double MaxMarginRatio = 0.4;

    /// <summary>Etiqueta cujos dados estão sendo preenchidos.</summary>
    public int ActiveContentIndex { get; private set; }

    public LabelContent ActiveContent => Document.Contents[ActiveContentIndex];

    /// <summary>Documento como deve ser impresso: etiquetas vazias no fim da lista não gastam material.</summary>
    public LabelDocument PrintableDocument
    {
        get
        {
            var filled = Document.Contents.ToList();
            while (Document.Composition.ContentMode == ContentMode.Individual && filled.Count > 1 && filled[^1].IsProductEmpty)
            {
                filled.RemoveAt(filled.Count - 1);
            }

            return filled.Count == Document.Contents.Count ? Document : Document with { Contents = filled };
        }
    }

    /// <summary>Muda o tamanho da etiqueta.</summary>
    /// <param name="size">Tamanho físico.</param>
    /// <param name="scaleElements">Adapta os elementos proporcionalmente; do contrário eles só são mantidos dentro da etiqueta.</param>
    public void SetLabelSize(SizeMm size, bool scaleElements)
    {
        var limited = new SizeMm(
            Math.Clamp(size.Width, LabelDocumentValidator.MinLabelSideMm, LabelDocumentValidator.MaxLabelWidthMm),
            Math.Clamp(size.Height, LabelDocumentValidator.MinLabelSideMm, LabelDocumentValidator.MaxLabelHeightMm));
        if (limited != Document.LabelSize)
        {
            Resize(Document with { LabelSize = limited }, scaleElements);
        }
    }

    public void SetOrientation(LabelOrientation orientation, bool scaleElements)
    {
        if (orientation != Document.Orientation)
        {
            Resize(Document with { Orientation = orientation }, scaleElements);
        }
    }

    public void SetMargins(Margins margins)
    {
        if (margins != Document.Margins)
        {
            Commit(Document with { Margins = FitMargins(margins, Document.DesignSize) }, mergeKey: "margins");
        }
    }

    /// <summary>Altera quantidade, disposição, espaçamentos ou o modo de conteúdo.</summary>
    public void UpdateComposition(Func<CompositionSettings, CompositionSettings> change, string? mergeKey = null)
    {
        ArgumentNullException.ThrowIfNull(change);
        var composition = change(Document.Composition);
        if (composition != Document.Composition)
        {
            Commit(
                Document with { Composition = composition, Contents = ArrangeContents(Document.Contents, composition) },
                mergeKey);
        }
    }

    public void ActivateContent(int index)
    {
        var target = Math.Clamp(index, 0, Document.Contents.Count - 1);
        if (target != ActiveContentIndex)
        {
            ActiveContentIndex = target;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Altera os dados da etiqueta ativa.</summary>
    public void UpdateActiveContent(Func<LabelContent, LabelContent> change, string? mergeKey = null)
    {
        ArgumentNullException.ThrowIfNull(change);
        var contents = Document.Contents.ToArray();
        contents[ActiveContentIndex] = change(contents[ActiveContentIndex]);
        if (contents[ActiveContentIndex] != ActiveContent)
        {
            Commit(Document with { Contents = contents }, mergeKey is null ? null : $"{mergeKey}:{ActiveContentIndex}");
        }
    }

    /// <summary>O nome da loja é o mesmo em todas as etiquetas.</summary>
    public void SetStoreName(string storeName)
    {
        if (Document.Contents.Any(content => content.StoreName != storeName))
        {
            Commit(
                Document with { Contents = [.. Document.Contents.Select(content => content with { StoreName = storeName })] },
                mergeKey: "store");
        }
    }

    /// <summary>
    /// Preenche com produtos. Um único item ocupa a etiqueta ativa; vários passam a composição para etiquetas diferentes.
    /// </summary>
    /// <param name="contents">Dados de cada etiqueta, na ordem de impressão.</param>
    /// <param name="append">Acrescenta ao final em vez de substituir a lista atual.</param>
    public void FillWith(IReadOnlyList<LabelContent> contents, bool append)
    {
        ArgumentNullException.ThrowIfNull(contents);
        if (contents.Count == 0)
        {
            return;
        }

        var storeName = ActiveContent.StoreName;
        List<LabelContent> incoming = [.. contents.Select(content => content with { StoreName = storeName })];
        if (incoming.Count == 1 && !append)
        {
            var updated = Document.Contents.ToArray();
            updated[ActiveContentIndex] = incoming[0];
            Commit(Document with { Contents = updated });
            return;
        }

        var kept = append ? Document.Contents.Where(content => !content.IsProductEmpty).ToList() : [];
        var composition = Document.Composition with { ContentMode = ContentMode.Individual };
        List<LabelContent> combined = [.. kept, .. incoming];
        ActiveContentIndex = append ? Math.Min(kept.Count, combined.Count - 1) : 0;
        Commit(Document with
        {
            Composition = composition,
            Contents = ArrangeContents([.. combined.Take(LabelDocumentValidator.MaxContents)], composition),
        });
    }

    /// <summary>
    /// Troca todas as etiquetas pelas recebidas, uma por item, mantendo o desenho e a loja: imprime exatamente o que foi pedido, mesmo
    /// quando é uma só.
    /// </summary>
    public void ReplaceContents(IReadOnlyList<LabelContent> contents)
    {
        ArgumentNullException.ThrowIfNull(contents);
        if (contents.Count == 0)
        {
            return;
        }

        var storeName = ActiveContent.StoreName;
        var composition = Document.Composition with { ContentMode = ContentMode.Individual };
        ActiveContentIndex = 0;
        Commit(Document with
        {
            Composition = composition,
            Contents = ArrangeContents(
                [.. contents.Take(LabelDocumentValidator.MaxContents).Select(content => content with { StoreName = storeName })], composition),
        });
    }

    public void AddEmptyContent()
    {
        var storeName = ActiveContent.StoreName;
        ActiveContentIndex = Document.Contents.Count;
        Commit(Document with { Contents = [.. Document.Contents, LabelContent.Empty with { StoreName = storeName }] });
    }

    public void DuplicateContent(int index)
    {
        var contents = Document.Contents.ToList();
        contents.Insert(index + 1, contents[index]);
        ActiveContentIndex = index + 1;
        Commit(Document with { Contents = contents });
    }

    public void RemoveContent(int index)
    {
        var contents = Document.Contents.ToList();
        var storeName = contents[index].StoreName;
        contents.RemoveAt(index);
        if (contents.Count == 0)
        {
            contents.Add(LabelContent.Empty with { StoreName = storeName });
        }

        ActiveContentIndex = Math.Min(ActiveContentIndex, contents.Count - 1);
        Commit(Document with { Contents = ArrangeContents(contents, Document.Composition) });
    }

    public void MoveContent(int index, int step)
    {
        var target = index + step;
        if (target < 0 || target >= Document.Contents.Count)
        {
            return;
        }

        var contents = Document.Contents.ToArray();
        (contents[index], contents[target]) = (contents[target], contents[index]);
        ActiveContentIndex = target;
        Commit(Document with { Contents = contents });
    }

    /// <summary>Apaga os dados digitados de todas as etiquetas. O nome da loja e o desenho permanecem.</summary>
    public void ClearContents()
    {
        var empty = LabelContent.Empty with { StoreName = ActiveContent.StoreName };
        ActiveContentIndex = 0;
        Commit(Document with { Contents = ArrangeContents([empty], Document.Composition) });
    }

    private void Resize(LabelDocument resized, bool scaleElements)
    {
        var size = resized.DesignSize;
        var margins = FitMargins(resized.Margins, size);
        var elements = scaleElements
            ? LayoutScaler.Scale(Document.Elements, Document.DesignSize, Document.Margins, size, margins)
            : [.. Document.Elements.Select(element => KeepInside(element, size))];
        Commit(resized with { Elements = elements, Margins = margins });
    }

    private static LabelElement KeepInside(LabelElement element, SizeMm size)
    {
        var copy = element.Clone();
        copy.KeepInside(size);
        return copy;
    }

    private static Margins FitMargins(Margins margins, SizeMm size) => new(
        Math.Clamp(margins.Left, 0, size.Width * MaxMarginRatio),
        Math.Clamp(margins.Top, 0, size.Height * MaxMarginRatio),
        Math.Clamp(margins.Right, 0, size.Width * MaxMarginRatio),
        Math.Clamp(margins.Bottom, 0, size.Height * MaxMarginRatio));

    /// <summary>
    /// No modo individual a lista tem ao menos uma entrada por posição da composição, para que todas possam ser preenchidas;
    /// entradas vazias que sobrarem no fim são retiradas.
    /// </summary>
    private static IReadOnlyList<LabelContent> ArrangeContents(IReadOnlyList<LabelContent> contents, CompositionSettings composition)
    {
        if (composition.ContentMode == ContentMode.Repeat)
        {
            return contents;
        }

        var arranged = contents.ToList();
        while (arranged.Count > composition.Count && arranged[^1].IsProductEmpty)
        {
            arranged.RemoveAt(arranged.Count - 1);
        }

        while (arranged.Count < composition.Count)
        {
            arranged.Add(LabelContent.Empty with { StoreName = arranged[0].StoreName });
        }

        return arranged;
    }
}
