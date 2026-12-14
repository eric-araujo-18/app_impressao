using LabelStudio.Application.Editing;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.Controls.Designer;

/// <summary>Alça de redimensionamento na posição em que é desenhada, em milímetros.</summary>
public readonly record struct DesignerHandle(ResizeHandle Kind, double X, double Y);

/// <summary>
/// Descobre qual etiqueta, elemento ou alça está em uma posição da tela. As posições são em milímetros; as folgas do ponteiro
/// são constantes na tela, por isso dependem do zoom.
/// </summary>
/// <param name="session">Etiqueta em edição.</param>
/// <param name="layout">Composição exibida; nulo antes da primeira exibição.</param>
/// <param name="unitsPerMillimeter">Unidades da tela por milímetro.</param>
internal sealed class DesignerHitTest(LabelEditingSession session, DesignerLayout? layout, double unitsPerMillimeter)
{
    private const double HandleReach = 8;
    private const double ClickReach = 4;

    /// <summary>Abaixo disso, duas alças no mesmo lado ficariam uma sobre a outra.</summary>
    private const double MinSideForExtraHandles = 20;

    public DesignerLabel? FindLabel(double x, double y) =>
        layout?.Labels.FirstOrDefault(label => label.ContentIndex is not null && label.Bounds.Contains(x, y));

    public (LabelElement Element, DesignerLabel Label)? FindElement(double x, double y)
    {
        if (FindLabel(x, y) is not { } label)
        {
            return null;
        }

        var (localX, localY) = (x - label.Bounds.X, y - label.Bounds.Y);
        var candidates = session.Document.Elements.Where(element => element.IsVisible && IsHit(element, localX, localY)).ToList();

        // Um elemento já selecionado pode ser arrastado mesmo quando há outro por cima dele.
        var found = candidates.LastOrDefault(element => session.SelectedIds.Contains(element.Id)) ?? candidates.LastOrDefault();
        return found is null ? null : (found, label);
    }

    /// <summary>Procura uma alça do único elemento selecionado.</summary>
    /// <param name="activeLabel">Etiqueta em que as alças estão desenhadas.</param>
    /// <param name="x">Posição horizontal, em milímetros.</param>
    /// <param name="y">Posição vertical, em milímetros.</param>
    public ResizeHandle? FindHandle(DesignerLabel? activeLabel, double x, double y)
    {
        if (activeLabel is not { } label || session.SelectedElements is not [var element])
        {
            return null;
        }

        // Em caixas pequenas as alças cobririam tudo: o miolo continua servindo para mover.
        var reach = HandleReach / unitsPerMillimeter;
        var bounds = DesignerInteraction.ToView(element.Bounds, label);
        var core = Inflate(bounds, -Math.Min(reach, bounds.Width * 0.25), -Math.Min(reach, bounds.Height * 0.25));
        if (core.Contains(x, y))
        {
            return null;
        }

        ResizeHandle? nearest = null;
        var best = double.MaxValue;
        foreach (var handle in GetHandles(element, label))
        {
            var distance = Math.Max(Math.Abs(handle.X - x), Math.Abs(handle.Y - y));
            if (distance <= reach && distance < best)
            {
                best = distance;
                nearest = handle.Kind;
            }
        }

        return nearest;
    }

    /// <summary>Alças que cabem no elemento sem ficarem umas sobre as outras.</summary>
    public IReadOnlyList<DesignerHandle> GetHandles(LabelElement element, DesignerLabel label)
    {
        var box = DesignerInteraction.ToView(element.Bounds, label);
        var isHorizontalLine = element.Kind == ElementKind.Line && box.Width >= box.Height;
        var isVerticalLine = element.Kind == ElementKind.Line && !isHorizontalLine;
        var hasRoomX = box.Width * unitsPerMillimeter >= MinSideForExtraHandles;
        var hasRoomY = box.Height * unitsPerMillimeter >= MinSideForExtraHandles;
        if (element.Kind != ElementKind.Line && !hasRoomX && !hasRoomY)
        {
            return [new(ResizeHandle.BottomRight, box.Right, box.Bottom)];
        }

        List<DesignerHandle> handles = [];
        if (element.Kind != ElementKind.Line && hasRoomY)
        {
            handles.AddRange(
            [
                new(ResizeHandle.TopLeft, box.X, box.Y),
                new(ResizeHandle.TopRight, box.Right, box.Y),
                new(ResizeHandle.BottomRight, box.Right, box.Bottom),
                new(ResizeHandle.BottomLeft, box.X, box.Bottom),
            ]);
        }

        if (!isVerticalLine)
        {
            handles.AddRange([new(ResizeHandle.Left, box.X, box.CenterY), new(ResizeHandle.Right, box.Right, box.CenterY)]);
        }

        if (isVerticalLine || (hasRoomX && !isHorizontalLine))
        {
            handles.AddRange([new(ResizeHandle.Top, box.CenterX, box.Y), new(ResizeHandle.Bottom, box.CenterX, box.Bottom)]);
        }

        return handles;
    }

    private static RectMm Inflate(RectMm bounds, double horizontal, double vertical) =>
        new(bounds.X - horizontal, bounds.Y - vertical, bounds.Width + (2 * horizontal), bounds.Height + (2 * vertical));

    private bool IsHit(LabelElement element, double x, double y)
    {
        var reach = ClickReach / unitsPerMillimeter;
        var bounds = element.Bounds;
        if (element.Kind != ElementKind.Frame)
        {
            // Linhas e caixas finas ganham uma folga, para não exigir pontaria.
            return Inflate(bounds, Math.Max(0, reach - (bounds.Width / 2)), Math.Max(0, reach - (bounds.Height / 2))).Contains(x, y);
        }

        // O interior da moldura fica livre para os elementos que estão dentro dela.
        var border = Math.Max(reach, element.StrokeMm);
        return Inflate(bounds, reach, reach).Contains(x, y) && !Inflate(bounds, -border, -border).Contains(x, y);
    }
}
