using System.Collections.Concurrent;
using System.Text;
using SkiaSharp;

namespace LabelStudio.Rendering.Fonts;

/// <summary>Converte texto em glifos posicionáveis, trocando de fonte apenas nos caracteres que a escolhida não possui.</summary>
internal sealed class TextShaper(FontProvider fonts)
{
    private readonly ConcurrentDictionary<ResolvedTypeface, FontProportions> _proportions = new();

    public ShapedText Shape(string text, string family, bool isBold, bool isItalic)
    {
        var main = fonts.GetTypeface(family, isBold, isItalic);
        var glyphs = new List<ShapedGlyph>(text.Length);
        using var mainFont = GlyphOutlineCache.CreateFont(main);
        var index = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var glyph = mainFont.GetGlyph(rune.Value);
            if (glyph != 0 || fonts.GetFallback(rune.Value, isBold, isItalic) is not { } fallback)
            {
                glyphs.Add(new ShapedGlyph(main, glyph, GetAdvance(mainFont, glyph), index, Rune.IsWhiteSpace(rune)));
            }
            else
            {
                using var fallbackFont = GlyphOutlineCache.CreateFont(fallback);
                var fallbackGlyph = fallbackFont.GetGlyph(rune.Value);
                glyphs.Add(new ShapedGlyph(fallback, fallbackGlyph, GetAdvance(fallbackFont, fallbackGlyph), index, Rune.IsWhiteSpace(rune)));
            }

            index += rune.Utf16SequenceLength;
        }

        return new ShapedText(text, glyphs);
    }

    public FontProportions GetProportions(string family, bool isBold, bool isItalic) =>
        _proportions.GetOrAdd(fonts.GetTypeface(family, isBold, isItalic), static typeface =>
        {
            using var font = GlyphOutlineCache.CreateFont(typeface);
            var metrics = font.Metrics;
            var capHeight = metrics.CapHeight > 0 ? metrics.CapHeight : -metrics.Ascent * 0.78f;
            return new FontProportions(
                -metrics.Ascent / GlyphOutlineCache.EmSize,
                metrics.Descent / GlyphOutlineCache.EmSize,
                Math.Max(0, metrics.Leading) / GlyphOutlineCache.EmSize,
                capHeight / GlyphOutlineCache.EmSize);
        });

    private static double GetAdvance(SKFont font, ushort glyph)
    {
        ReadOnlySpan<ushort> glyphs = [glyph];
        Span<float> widths = stackalloc float[1];
        font.GetGlyphWidths(glyphs, widths, []);
        return widths[0] / GlyphOutlineCache.EmSize;
    }
}
