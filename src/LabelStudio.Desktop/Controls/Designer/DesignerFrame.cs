using LabelStudio.Application.Editing;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Rendering.Canvas;
using SkiaSharp;

namespace LabelStudio.Desktop.Controls.Designer;

/// <summary>Tudo que é preciso para desenhar a área de trabalho uma vez.</summary>
internal sealed record DesignerFrame
{
    public required LabelEditingSession Session { get; init; }

    public required DesignerInteraction Interaction { get; init; }

    public required DesignerLayout Layout { get; init; }

    /// <summary>Itens posicionados em pontos da impressora.</summary>
    public required ScenePage Page { get; init; }

    /// <summary>Problemas de elementos que não puderam ser desenhados.</summary>
    public IReadOnlyList<ValidationIssue> Omissions { get; init; } = [];

    public required PrintResolution Resolution { get; init; }

    public required ScenePainter Painter { get; init; }

    public required DesignerPalette Palette { get; init; }

    /// <summary>Pontos que serão impressos; presente apenas no modo de resultado, em que nada pode ser editado.</summary>
    public SKImage? Result { get; init; }

    /// <summary>Unidades da tela por milímetro.</summary>
    public required float Scale { get; init; }

    /// <summary>Pontos do monitor por unidade da tela.</summary>
    public required float PixelScale { get; init; }

    /// <summary>Posição do canto da composição na tela.</summary>
    public required SKPoint Origin { get; init; }

    public required SKSize Viewport { get; init; }

    public double? PrintableWidthMm { get; init; }

    public LengthUnit Unit { get; init; }

    public bool ShowGrid { get; init; }

    public bool IsEditing => Result is null;

    /// <summary>Converte milímetros do conteúdo para a tela.</summary>
    public SKRect ToScreen(RectMm area) => new(
        Origin.X + ((float)area.X * Scale),
        Origin.Y + ((float)area.Y * Scale),
        Origin.X + ((float)area.Right * Scale),
        Origin.Y + ((float)area.Bottom * Scale));
}
