using LabelStudio.Application.Scenes;
using LabelStudio.Rendering.Fonts;
using SkiaSharp;

namespace LabelStudio.Rendering.Canvas;

/// <summary>Desenha linhas de texto a partir dos contornos dos glifos, com posições lineares em qualquer escala.</summary>
internal sealed class GlyphPainter(TextShaper shaper, GlyphOutlineCache outlines)
{
    public void Draw(SKCanvas canvas, IEnumerable<SceneTextLine> lines, SceneFont font, SKPaint paint)
    {
        var scale = (float)(font.SizeDots / GlyphOutlineCache.EmSize);
        foreach (var line in lines)
        {
            var x = line.X;
            foreach (var glyph in shaper.Shape(line.Text, font.Family, font.IsBold, font.IsItalic).Glyphs)
            {
                if (!glyph.IsWhiteSpace && outlines.Get(glyph.Typeface, glyph.Glyph) is { } outline)
                {
                    canvas.Save();
                    canvas.Translate((float)x, (float)line.Baseline);
                    canvas.Scale(scale);
                    canvas.DrawPath(outline, paint);
                    canvas.Restore();
                }

                x += (glyph.Advance * font.SizeDots) + font.LetterSpacingDots;
            }
        }
    }
}
