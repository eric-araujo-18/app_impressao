namespace LabelStudio.Rendering.Fonts;

/// <summary>Glifo com avanço proporcional ao corpo da fonte (1 equivale ao corpo inteiro).</summary>
internal readonly record struct ShapedGlyph(ResolvedTypeface Typeface, ushort Glyph, double Advance, int TextIndex, bool IsWhiteSpace);

/// <summary>Métricas verticais proporcionais ao corpo da fonte, todas positivas.</summary>
internal readonly record struct FontProportions(double Ascent, double Descent, double Leading, double CapHeight)
{
    public double Height => Ascent + Descent;
}

/// <summary>Texto convertido em glifos, independente do tamanho.</summary>
internal sealed class ShapedText(string text, IReadOnlyList<ShapedGlyph> glyphs)
{
    public string Text { get; } = text;

    public IReadOnlyList<ShapedGlyph> Glyphs { get; } = glyphs;

    /// <summary>Largura de um trecho; o espaçamento extra só existe entre glifos.</summary>
    public double Measure(int start, int count, double sizeDots, double letterSpacingDots)
    {
        double advance = 0;
        for (var index = start; index < start + count; index++)
        {
            advance += Glyphs[index].Advance;
        }

        return (advance * sizeDots) + (Math.Max(0, count - 1) * letterSpacingDots);
    }

    public double Measure(double sizeDots, double letterSpacingDots) => Measure(0, Glyphs.Count, sizeDots, letterSpacingDots);

    /// <summary>Texto original correspondente a um trecho de glifos.</summary>
    public string GetText(int start, int count)
    {
        if (count <= 0)
        {
            return string.Empty;
        }

        var from = Glyphs[start].TextIndex;
        var end = start + count;
        var to = end < Glyphs.Count ? Glyphs[end].TextIndex : Text.Length;
        return Text[from..to];
    }
}
