using System.Collections.Concurrent;
using SkiaSharp;

namespace LabelStudio.Rendering.Fonts;

/// <summary>
/// Contornos dos glifos em tamanho fixo, escalados na hora de desenhar. Sem ajuste (hinting) dependente do tamanho,
/// a mesma linha ocupa exatamente a mesma largura no preview com zoom e na impressão.
/// </summary>
internal sealed class GlyphOutlineCache
{
    /// <summary>Corpo em que os contornos são extraídos. Grande o bastante para não perder precisão nas curvas.</summary>
    public const float EmSize = 1024;

    private const float SyntheticSlant = -0.22f;

    private readonly ConcurrentDictionary<(ResolvedTypeface Typeface, ushort Glyph), SKPath?> _outlines = new();

    public SKPath? Get(ResolvedTypeface typeface, ushort glyph) =>
        _outlines.GetOrAdd((typeface, glyph), static key =>
        {
            using var font = CreateFont(key.Typeface);
            return font.GetGlyphPath(key.Glyph);
        });

    public static SKFont CreateFont(ResolvedTypeface typeface) => new(typeface.Typeface, EmSize)
    {
        Hinting = SKFontHinting.None,
        LinearMetrics = true,
        Subpixel = true,
        Embolden = typeface.NeedsEmbolden,
        SkewX = typeface.NeedsSlant ? SyntheticSlant : 0,
    };
}
