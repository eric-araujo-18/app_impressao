using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Presets;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Editing;

/// <summary>Seleção e alteração dos elementos.</summary>
public sealed partial class LabelEditingSession
{
    private const double DuplicateOffsetMm = 2;

    public IReadOnlyList<Guid> SelectedIds { get; private set; } = [];

    /// <summary>Elementos selecionados, do fundo para a frente.</summary>
    public IReadOnlyList<LabelElement> SelectedElements => [.. Document.Elements.Where(element => SelectedIds.Contains(element.Id))];

    public void Select(params IEnumerable<Guid> ids)
    {
        var visible = Document.Elements.Where(element => element.IsVisible).Select(element => element.Id).ToHashSet();
        List<Guid> selection = [.. ids.Distinct().Where(visible.Contains)];
        if (!selection.SequenceEqual(SelectedIds))
        {
            SelectedIds = selection;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public void ToggleSelection(Guid id) =>
        Select(SelectedIds.Contains(id) ? SelectedIds.Where(selected => selected != id) : SelectedIds.Append(id));

    public void SelectAll() => Select(Document.Elements.Select(element => element.Id));

    /// <summary>Seleciona o próximo elemento (ou o anterior, com passo negativo), em ordem circular.</summary>
    public void SelectNext(int step)
    {
        var visible = Document.Elements.Where(element => element.IsVisible).Select(element => element.Id).ToList();
        if (visible.Count == 0)
        {
            return;
        }

        var current = SelectedIds.Count > 0 ? visible.IndexOf(SelectedIds[^1]) : (step > 0 ? -1 : 0);
        Select(visible[(((current + step) % visible.Count) + visible.Count) % visible.Count]);
    }

    public bool IsFieldActive(ElementKind kind) => Document.Elements.Any(element => element.Kind == kind && element.IsVisible);

    /// <summary>
    /// Mostra ou oculta um campo. Ao ocultar, a posição e a formatação são guardadas; ao mostrar pela primeira vez, o campo
    /// é criado no primeiro espaço livre.
    /// </summary>
    /// <returns>Falso quando o campo novo ficou sobre outros por falta de espaço.</returns>
    public bool SetFieldActive(ElementKind kind, bool isActive)
    {
        var matches = Document.Elements.Where(element => element.Kind == kind).Select(element => element.Id).ToHashSet();
        if (matches.Count == 0)
        {
            return !isActive || AddElement(kind);
        }

        if (IsFieldActive(kind) != isActive)
        {
            ChangeElements(matches, element => element.IsVisible = isActive);
        }

        return true;
    }

    /// <summary>Acrescenta um elemento e o seleciona.</summary>
    /// <returns>Falso quando ele ficou sobre outros por falta de espaço.</returns>
    public bool AddElement(ElementKind kind)
    {
        var element = ElementFactory.Create(kind, Document.DesignSize, Document.Margins, Document.Elements);
        if (kind.IsText() && Document.Elements.FirstOrDefault(other => other.Kind.IsText()) is { } reference)
        {
            element.FontFamily = reference.FontFamily;
        }

        var isFree = kind == ElementKind.Frame || !Document.Elements.Any(other =>
            other.IsVisible && other.Kind != ElementKind.Frame && other.Bounds.Intersects(element.Bounds));
        Commit(Document with { Elements = [.. Document.Elements, element] });
        Select(element.Id);
        return isFree;
    }

    /// <summary>Altera um elemento, mantendo-o dentro da etiqueta.</summary>
    public void UpdateElement(Guid id, Action<LabelElement> change, string? mergeKey = null) =>
        ChangeElements([id], change, mergeKey);

    /// <summary>Altera todos os elementos selecionados, mantendo-os dentro da etiqueta.</summary>
    public void UpdateSelection(Action<LabelElement> change, string? mergeKey = null) =>
        ChangeElements([.. SelectedIds], change, mergeKey);

    /// <summary>Move a seleção como um bloco, que para ao encostar na borda da etiqueta.</summary>
    public void MoveSelection(double deltaX, double deltaY, string? mergeKey = null)
    {
        var selected = SelectedElements;
        if (selected.Count == 0)
        {
            return;
        }

        var bounds = ElementArranger.GetBounds([.. selected.Select(element => element.Bounds)]);
        var size = Document.DesignSize;
        var x = Math.Clamp(deltaX, Math.Min(0, -bounds.X), Math.Max(0, size.Width - bounds.Right));
        var y = Math.Clamp(deltaY, Math.Min(0, -bounds.Y), Math.Max(0, size.Height - bounds.Bottom));
        if (Math.Abs(x) < RectMm.Tolerance && Math.Abs(y) < RectMm.Tolerance)
        {
            return;
        }

        UpdateSelection(
            element =>
            {
                element.XMm = Round(element.XMm + x);
                element.YMm = Round(element.YMm + y);
            },
            mergeKey);
    }

    /// <summary>
    /// Remove a seleção. Um campo de dados é apenas desativado, preservando a formatação, a não ser que exista outro igual.
    /// </summary>
    public void DeleteSelection()
    {
        if (SelectedIds.Count == 0)
        {
            return;
        }

        var elements = Document.Elements.ToList();
        foreach (var id in SelectedIds)
        {
            var index = elements.FindIndex(element => element.Id == id);
            var element = elements[index];
            if (element.Kind.IsDataField() && elements.Count(other => other.Kind == element.Kind) == 1)
            {
                elements[index] = element.Clone();
                elements[index].IsVisible = false;
            }
            else
            {
                elements.RemoveAt(index);
            }
        }

        Commit(Document with { Elements = elements });
    }

    public void DuplicateSelection()
    {
        var size = Document.DesignSize;
        var copies = SelectedElements
            .Select(element =>
            {
                var copy = element.CloneAsNew();
                copy.XMm += DuplicateOffsetMm;
                copy.YMm += DuplicateOffsetMm;
                copy.KeepInside(size);
                return copy;
            })
            .ToList();
        if (copies.Count > 0)
        {
            Commit(Document with { Elements = [.. Document.Elements, .. copies] });
            Select(copies.Select(copy => copy.Id));
        }
    }

    /// <summary>Alinha vários elementos entre si, ou um único elemento às margens da etiqueta.</summary>
    public void AlignSelection(AlignmentEdge edge)
    {
        var selected = SelectedElements;
        if (selected.Count == 0)
        {
            return;
        }

        List<RectMm> boxes = [.. selected.Select(element => element.Bounds)];
        var reference = boxes.Count > 1 ? ElementArranger.GetBounds(boxes) : Document.Margins.GetContentArea(Document.DesignSize);
        ApplyBounds(selected, ElementArranger.Align(boxes, edge, reference));
    }

    /// <summary>
    /// Iguala os espaços entre os elementos. Três ou mais selecionados são distribuídos entre o primeiro e o último; com menos,
    /// a referência é a área útil e, sem seleção, entram todos os campos visíveis.
    /// </summary>
    public void DistributeSelection(DistributionAxis axis)
    {
        var selected = SelectedElements.Count >= 2
            ? SelectedElements
            : [.. Document.Elements.Where(element => element.IsVisible && element.Kind != ElementKind.Frame)];
        List<RectMm> boxes = [.. selected.Select(element => element.Bounds)];
        var isWithinSelection = SelectedElements.Count >= 3;
        var reference = isWithinSelection ? ElementArranger.GetBounds(boxes) : Document.Margins.GetContentArea(Document.DesignSize);
        ApplyBounds(selected, ElementArranger.Distribute(boxes, axis, reference));
    }

    /// <summary>Reposiciona todos os campos visíveis em uma disposição equilibrada.</summary>
    public void ArrangeAutomatically() =>
        Commit(Document with { Elements = AutoArranger.Arrange(Document.Elements, Document.DesignSize, Document.Margins) });

    public void BringSelectionToFront() => ReorderSelection(toFront: true);

    public void SendSelectionToBack() => ReorderSelection(toFront: false);

    private void ReorderSelection(bool toFront)
    {
        var selected = Document.Elements.Where(element => SelectedIds.Contains(element.Id));
        var others = Document.Elements.Where(element => !SelectedIds.Contains(element.Id));
        List<LabelElement> ordered = toFront ? [.. others, .. selected] : [.. selected, .. others];
        if (!ordered.SequenceEqual(Document.Elements))
        {
            Commit(Document with { Elements = ordered });
        }
    }

    private void ApplyBounds(IReadOnlyList<LabelElement> elements, IReadOnlyList<RectMm> boxes)
    {
        var targets = elements.Select((element, index) => (element.Id, Box: boxes[index])).ToDictionary(item => item.Id, item => item.Box);
        ChangeElements(
            [.. targets.Keys],
            element =>
            {
                element.XMm = Round(targets[element.Id].X);
                element.YMm = Round(targets[element.Id].Y);
            });
    }

    private void ChangeElements(HashSet<Guid> ids, Action<LabelElement> change, string? mergeKey = null)
    {
        if (ids.Count == 0)
        {
            return;
        }

        var size = Document.DesignSize;
        Commit(
            Document with
            {
                Elements = [.. Document.Elements.Select(element =>
                {
                    if (!ids.Contains(element.Id))
                    {
                        return element;
                    }

                    var copy = element.Clone();
                    change(copy);
                    copy.WidthMm = Math.Max(copy.MinimumSideMm, copy.WidthMm);
                    copy.HeightMm = Math.Max(copy.MinimumSideMm, copy.HeightMm);
                    copy.KeepInside(size);
                    return copy;
                })],
            },
            mergeKey);
    }

    /// <summary>Centésimos de milímetro são mais finos que qualquer ponto de impressão e evitam dízimas nos campos.</summary>
    private static double Round(double value) => Math.Round(value, 2);
}
