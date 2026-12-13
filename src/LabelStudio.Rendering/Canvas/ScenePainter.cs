using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Enums;
using LabelStudio.Rendering.Fonts;
using SkiaSharp;

namespace LabelStudio.Rendering.Canvas;

/// <summary>
/// Desenho vetorial da cena, usado no editor e no PDF. A unidade do canvas é o ponto da impressora: o zoom é só uma escala,
/// nunca um novo layout.
/// </summary>
public sealed class ScenePainter
{
    private static readonly SKColor PlaceholderColor = new(0x9A, 0xA5, 0xB5);

    private readonly GlyphPainter _glyphs;

    public ScenePainter(FontProvider fonts)
    {
        _glyphs = new GlyphPainter(new TextShaper(fonts), new GlyphOutlineCache());
    }

    /// <summary>Desenha os itens na ordem recebida, com a origem do canvas no canto superior esquerdo da página.</summary>
    public void Draw(SKCanvas canvas, IEnumerable<SceneItem> items)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(items);
        using var ink = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        using var placeholder = new SKPaint { Color = PlaceholderColor, IsAntialias = true };
        using var paper = new SKPaint { Color = SKColors.White, IsAntialias = true };
        foreach (var item in items)
        {
            DrawItem(canvas, item, item.IsPlaceholder ? placeholder : ink, paper);
        }
    }

    private void DrawItem(SKCanvas canvas, SceneItem item, SKPaint ink, SKPaint paper)
    {
        switch (item)
        {
            case SceneFill fill:
                canvas.DrawRect(ToRect(fill.Bounds), ink);
                break;
            case SceneFrame frame:
                foreach (var stroke in frame.GetStrokes())
                {
                    canvas.DrawRect(ToRect(stroke), ink);
                }

                break;
            case SceneText text:
                DrawLocal(canvas, text, () =>
                {
                    if (text.IsInverted)
                    {
                        canvas.DrawRect(0, 0, text.LocalWidth, text.LocalHeight, ink);
                    }

                    _glyphs.Draw(canvas, text.Lines, text.Font, text.IsInverted ? paper : ink);
                });
                break;
            case SceneBarcode barcode:
                DrawLocal(canvas, barcode, () =>
                {
                    foreach (var bar in barcode.GetBlackRects())
                    {
                        canvas.DrawRect(ToRect(bar), ink);
                    }

                    if (barcode.TextFont is { } font)
                    {
                        _glyphs.Draw(canvas, barcode.TextLines, font, ink);
                    }
                });
                break;
        }
    }

    /// <summary>Prepara o canvas para desenhar no sentido de leitura do item e limita o desenho à área dele.</summary>
    private static void DrawLocal(SKCanvas canvas, SceneItem item, Action draw)
    {
        canvas.Save();
        canvas.ClipRect(ToRect(item.Bounds));
        switch (item.Rotation)
        {
            case LabelOrientation.Rotated90:
                canvas.Translate(item.Bounds.Right, item.Bounds.Y);
                canvas.RotateDegrees(90);
                break;
            case LabelOrientation.Rotated180:
                canvas.Translate(item.Bounds.Right, item.Bounds.Bottom);
                canvas.RotateDegrees(180);
                break;
            case LabelOrientation.Rotated270:
                canvas.Translate(item.Bounds.X, item.Bounds.Bottom);
                canvas.RotateDegrees(270);
                break;
            default:
                canvas.Translate(item.Bounds.X, item.Bounds.Y);
                break;
        }

        draw();
        canvas.Restore();
    }

    private static SKRect ToRect(DotRect rect) => new(rect.X, rect.Y, rect.Right, rect.Bottom);
}
