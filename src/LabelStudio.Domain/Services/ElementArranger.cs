using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Services;

/// <summary>Borda ou eixo usado para alinhar elementos.</summary>
public enum AlignmentEdge
{
    Left,
    HorizontalCenter,
    Right,
    Top,
    VerticalCenter,
    Bottom,
}

/// <summary>Direção em que os elementos são distribuídos.</summary>
public enum DistributionAxis
{
    Horizontal,
    Vertical,
}

/// <summary>Alinhamento e distribuição de elementos. Todas as funções preservam a ordem da lista recebida.</summary>
public static class ElementArranger
{
    /// <summary>Alinha as caixas à área de referência (a etiqueta, as margens ou a própria seleção).</summary>
    public static IReadOnlyList<RectMm> Align(IReadOnlyList<RectMm> boxes, AlignmentEdge edge, RectMm reference)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        return [.. boxes.Select(box => edge switch
        {
            AlignmentEdge.Left => box with { X = reference.X },
            AlignmentEdge.HorizontalCenter => box with { X = reference.CenterX - (box.Width / 2) },
            AlignmentEdge.Right => box with { X = reference.Right - box.Width },
            AlignmentEdge.Top => box with { Y = reference.Y },
            AlignmentEdge.VerticalCenter => box with { Y = reference.CenterY - (box.Height / 2) },
            AlignmentEdge.Bottom => box with { Y = reference.Bottom - box.Height },
            _ => box,
        })];
    }

    /// <summary>Distribui as caixas com espaços iguais, ocupando toda a área de referência.</summary>
    /// <remarks>Quando a soma dos tamanhos excede a área, os espaços ficam negativos e iguais: nada é redimensionado.</remarks>
    public static IReadOnlyList<RectMm> Distribute(IReadOnlyList<RectMm> boxes, DistributionAxis axis, RectMm reference)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        if (boxes.Count < 2)
        {
            return [.. boxes];
        }

        var horizontal = axis == DistributionAxis.Horizontal;
        var order = Enumerable.Range(0, boxes.Count)
            .OrderBy(index => horizontal ? boxes[index].CenterX : boxes[index].CenterY)
            .ToArray();
        var occupied = boxes.Sum(box => horizontal ? box.Width : box.Height);
        var available = horizontal ? reference.Width : reference.Height;
        var gap = (available - occupied) / (boxes.Count - 1);

        var result = boxes.ToArray();
        var position = horizontal ? reference.X : reference.Y;
        foreach (var index in order)
        {
            var box = boxes[index];
            result[index] = horizontal ? box with { X = position } : box with { Y = position };
            position += (horizontal ? box.Width : box.Height) + gap;
        }

        return result;
    }

    /// <summary>Menor retângulo que contém todas as caixas.</summary>
    public static RectMm GetBounds(IReadOnlyList<RectMm> boxes)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        return boxes.Count == 0 ? default : boxes.Skip(1).Aggregate(boxes[0], (bounds, box) => bounds.Union(box));
    }
}
