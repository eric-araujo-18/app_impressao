using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Scenes;
using LabelStudio.Rendering.Fonts;
using SkiaSharp;

namespace LabelStudio.Rendering.Canvas;

/// <summary>
/// Gera a imagem de 1 bit na resolução exata da cabeça. Barras, linhas e molduras são preenchidas em pontos inteiros; só o
/// texto passa pelo Skia, e cada ponto fica preto quando a letra cobre pelo menos metade dele.
/// </summary>
public sealed class LabelRasterizer : ILabelRasterizer
{
    /// <summary>Luminosidade abaixo da qual o ponto é impresso (metade da escala de cinza).</summary>
    private const byte BlackThreshold = 128;

    private readonly GlyphPainter _glyphs;

    public LabelRasterizer(FontProvider fonts)
    {
        _glyphs = new GlyphPainter(new TextShaper(fonts), new GlyphOutlineCache());
    }

    public MonochromeBitmap Rasterize(ScenePage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return Rasterize(page.PrintableItems, page.Area);
    }

    public MonochromeBitmap Rasterize(IEnumerable<SceneItem> items, DotRect area)
    {
        ArgumentNullException.ThrowIfNull(items);
        var bitmap = new MonochromeBitmap(Math.Max(1, area.Width), Math.Max(1, area.Height));
        foreach (var item in items)
        {
            DrawItem(bitmap, item, -area.X, -area.Y);
        }

        return bitmap;
    }

    private void DrawItem(MonochromeBitmap bitmap, SceneItem item, int offsetX, int offsetY)
    {
        switch (item)
        {
            case SceneFill fill:
                bitmap.Fill(fill.Bounds.Offset(offsetX, offsetY));
                break;
            case SceneFrame frame:
                foreach (var stroke in frame.GetStrokes())
                {
                    bitmap.Fill(stroke.Offset(offsetX, offsetY));
                }

                break;
            case SceneText text:
                if (text.IsInverted)
                {
                    bitmap.Fill(text.Bounds.Offset(offsetX, offsetY));
                }

                DrawText(bitmap, text, text.Lines, text.Font, !text.IsInverted, offsetX, offsetY);
                break;
            case SceneBarcode barcode:
                foreach (var bar in barcode.GetBlackRects())
                {
                    bitmap.Fill(barcode.ToPage(bar).Offset(offsetX, offsetY));
                }

                if (barcode.TextFont is { } font)
                {
                    DrawText(bitmap, barcode, barcode.TextLines, font, black: true, offsetX, offsetY);
                }

                break;
        }
    }

    /// <summary>
    /// O texto é desenhado no sentido de leitura e só depois girado, ponto a ponto: letras giradas ficam idênticas às normais.
    /// </summary>
    private void DrawText(
        MonochromeBitmap bitmap,
        SceneItem item,
        IReadOnlyList<SceneTextLine> lines,
        SceneFont font,
        bool black,
        int offsetX,
        int offsetY)
    {
        if (lines.Count == 0)
        {
            return;
        }

        var local = RasterizeText(lines, font, item.LocalWidth, item.LocalHeight);
        bitmap.Draw(local.Rotate(item.Rotation), item.Bounds.X + offsetX, item.Bounds.Y + offsetY, black);
    }

    private MonochromeBitmap RasterizeText(IReadOnlyList<SceneTextLine> lines, SceneFont font, int width, int height)
    {
        var info = new SKImageInfo(width, height, SKColorType.Gray8, SKAlphaType.Opaque);
        using var surface = new SKBitmap(info);
        using (var canvas = new SKCanvas(surface))
        using (var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true })
        {
            canvas.Clear(SKColors.White);
            _glyphs.Draw(canvas, lines, font, paint);
        }

        var result = new MonochromeBitmap(width, height);
        var pixels = surface.GetPixelSpan();
        for (var y = 0; y < height; y++)
        {
            var row = pixels.Slice(y * surface.RowBytes, width);
            for (var x = 0; x < width; x++)
            {
                if (row[x] < BlackThreshold)
                {
                    result[x, y] = true;
                }
            }
        }

        return result;
    }
}
