using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Rendering.Canvas;
using SkiaSharp;

namespace LabelStudio.Rendering.Preview;

/// <summary>Miniaturas de modelos e do histórico.</summary>
public sealed class LabelThumbnailRenderer(ILabelLayoutEngine layoutEngine, ScenePainter painter)
{
    private const float PaperPadding = 6;
    private const float CornerRadius = 4;

    /// <summary>Desenha a primeira composição em PNG com fundo transparente, sem ultrapassar o tamanho indicado.</summary>
    public byte[] RenderPng(LabelDocument document, int maxWidth, int maxHeight, bool singleLabel = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        var visible = singleLabel ? document with { Composition = document.Composition with { Count = 1, SideMarginMm = 0 } } : document;
        var page = layoutEngine.LayoutComposition(visible, PrintResolution.Dpi203, 0, includePlaceholders: true).Pages[0];
        var scale = Math.Min((maxWidth - (2 * PaperPadding)) / page.WidthDots, (maxHeight - (2 * PaperPadding)) / page.HeightDots);
        var width = (int)Math.Ceiling((page.WidthDots * scale) + (2 * PaperPadding));
        var height = (int)Math.Ceiling((page.HeightDots * scale) + (2 * PaperPadding));

        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.Translate(PaperPadding, PaperPadding);
        using (var paper = new SKPaint { Color = SKColors.White, IsAntialias = true })
        using (var shadow = SKImageFilter.CreateDropShadow(0, 1, 2.5f, 2.5f, new SKColor(0, 0, 0, 70)))
        {
            paper.ImageFilter = shadow;
            foreach (var label in page.Labels)
            {
                var rect = SKRect.Create(label.Bounds.X * scale, label.Bounds.Y * scale, label.Bounds.Width * scale, label.Bounds.Height * scale);
                canvas.DrawRoundRect(rect, CornerRadius, CornerRadius, paper);
            }
        }

        canvas.Scale(scale);
        painter.Draw(canvas, page.Items);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
