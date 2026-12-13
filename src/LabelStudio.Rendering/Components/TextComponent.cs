using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Rendering.Fonts;

namespace LabelStudio.Rendering.Components;

/// <summary>Resultado da acomodação de um texto na caixa do elemento.</summary>
/// <param name="Font">Fonte com o corpo final.</param>
/// <param name="Lines">Linhas posicionadas.</param>
/// <param name="FontSizePt">Corpo final em pontos tipográficos.</param>
/// <param name="IsTruncated">Parte do texto não coube e foi omitida.</param>
internal sealed record TextLayout(SceneFont Font, IReadOnlyList<SceneTextLine> Lines, double FontSizePt, bool IsTruncated);

/// <summary>Quebra, reduz, corta e alinha textos dentro da caixa do elemento.</summary>
internal sealed class TextComponent(TextShaper shaper)
{
    private const double SizeStepPt = 0.25;
    private const string Ellipsis = "…";

    /// <summary>Folga para diferenças de arredondamento entre milímetros e pontos.</summary>
    private const double FitTolerance = 0.75;

    /// <param name="text">Texto a acomodar.</param>
    /// <param name="element">Elemento com as opções de fonte.</param>
    /// <param name="width">Largura da caixa, em pontos.</param>
    /// <param name="height">Altura da caixa, em pontos.</param>
    /// <param name="resolution">Resolução da impressora.</param>
    public TextLayout Layout(string text, LabelElement element, int width, int height, PrintResolution resolution)
    {
        var (paddingX, paddingY) = GetPadding(element, resolution);
        var area = (Width: Math.Max(1d, width - (2 * paddingX)), Height: Math.Max(1d, height - (2 * paddingY)));
        var paragraphs = text.ReplaceLineEndings("\n").Split('\n')
            .Select(line => shaper.Shape(line.Trim(), element.FontFamily, element.IsBold, element.IsItalic))
            .ToList();
        var proportions = shaper.GetProportions(element.FontFamily, element.IsBold, element.IsItalic);

        var requested = Math.Clamp(element.FontSizePt, LabelElement.MinFontSizePt, LabelElement.MaxFontSizePt);
        var sizePt = element.AutoShrink
            ? FindLargestFittingSize(paragraphs, proportions, element, requested, area, resolution)
            : requested;

        var measure = new Measure(resolution.PointsToDots(sizePt), resolution.PointsToDots(element.LetterSpacingPt));
        var wrapped = Wrap(paragraphs, measure, area.Width, canBreakWords: true, out _);
        var lineHeight = proportions.Height * measure.Size;
        var lineAdvance = GetLineAdvance(proportions, element, measure.Size);
        var capacity = 1 + (int)Math.Floor((area.Height - lineHeight + FitTolerance) / lineAdvance);
        var visibleCount = Math.Clamp(capacity, 1, Math.Max(1, wrapped.Count));
        var lines = wrapped.Take(visibleCount).ToList();
        var isTruncated = wrapped.Count > visibleCount;
        if (isTruncated)
        {
            lines[^1] = AddEllipsis(lines[^1], element, measure, area.Width);
        }

        // Uma caixa mais baixa que a própria linha corta o texto na vertical mesmo com uma única linha.
        isTruncated |= (proportions.CapHeight * measure.Size) > area.Height + FitTolerance;

        var blockHeight = lineHeight + ((lines.Count - 1) * lineAdvance);
        var top = paddingY + ((area.Height - blockHeight) / 2);
        var positioned = new List<SceneTextLine>(lines.Count);
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            var x = element.Alignment switch
            {
                TextAlignment.Center => paddingX + ((area.Width - line.Width) / 2),
                TextAlignment.Right => paddingX + area.Width - line.Width,
                _ => paddingX,
            };
            positioned.Add(new SceneTextLine(line.Text, x, top + (proportions.Ascent * measure.Size) + (index * lineAdvance), line.Width));
        }

        var font = new SceneFont(element.FontFamily, element.IsBold, element.IsItalic, measure.Size, measure.Spacing);
        return new TextLayout(font, positioned, sizePt, isTruncated);
    }

    /// <summary>Largura de uma única linha, usada pelos números dos códigos de barras.</summary>
    public double MeasureLine(string text, SceneFont font) =>
        shaper.Shape(text, font.Family, font.IsBold, font.IsItalic).Measure(font.SizeDots, font.LetterSpacingDots);

    /// <summary>Altura das maiúsculas e dos algarismos, em pontos.</summary>
    public double GetCapHeight(SceneFont font) =>
        shaper.GetProportions(font.Family, font.IsBold, font.IsItalic).CapHeight * font.SizeDots;

    /// <summary>Espessura da moldura usada no destaque, em pontos.</summary>
    public static int GetHighlightStroke(LabelElement element, PrintResolution resolution) =>
        Math.Max(1, resolution.ToDots(element.StrokeMm));

    private static (double X, double Y) GetPadding(LabelElement element, PrintResolution resolution) => element.Highlight switch
    {
        ElementHighlight.Box => (GetHighlightStroke(element, resolution) + resolution.ToExactDots(0.5), GetHighlightStroke(element, resolution)),
        ElementHighlight.Inverted => (resolution.ToExactDots(0.5), 0),
        _ => (0, 0),
    };

    private static double GetLineAdvance(FontProportions proportions, LabelElement element, double size) =>
        Math.Max(1, (proportions.Height + proportions.Leading) * size * Math.Clamp(element.LineSpacing, 0.5, 3));

    private static double FindLargestFittingSize(
        List<ShapedText> paragraphs,
        FontProportions proportions,
        LabelElement element,
        double requested,
        (double Width, double Height) area,
        PrintResolution resolution)
    {
        if (Fits(requested))
        {
            return requested;
        }

        var low = 0;
        var high = (int)Math.Floor((requested - LabelElement.MinFontSizePt) / SizeStepPt);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (Fits(LabelElement.MinFontSizePt + (middle * SizeStepPt)))
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return LabelElement.MinFontSizePt + (low * SizeStepPt);

        bool Fits(double sizePt)
        {
            var measure = new Measure(resolution.PointsToDots(sizePt), resolution.PointsToDots(element.LetterSpacingPt));
            var lines = Wrap(paragraphs, measure, area.Width, canBreakWords: false, out var hasOverflow);
            var height = (proportions.Height * measure.Size) + ((lines.Count - 1) * GetLineAdvance(proportions, element, measure.Size));
            return !hasOverflow && height <= area.Height + FitTolerance;
        }
    }

    /// <summary>Quebra os parágrafos em linhas; palavras maiores que a caixa são partidas ou apenas sinalizadas.</summary>
    private static List<Line> Wrap(List<ShapedText> paragraphs, Measure measure, double width, bool canBreakWords, out bool hasOverflow)
    {
        hasOverflow = false;
        var lines = new List<Line>();
        foreach (var paragraph in paragraphs)
        {
            var glyphs = paragraph.Glyphs;
            if (glyphs.Count == 0)
            {
                lines.Add(new Line(string.Empty, 0));
                continue;
            }

            var start = 0;
            while (start < glyphs.Count)
            {
                var end = FindLineEnd(paragraph, start, measure, width, canBreakWords, ref hasOverflow);
                var visibleEnd = end;
                while (visibleEnd > start && glyphs[visibleEnd - 1].IsWhiteSpace)
                {
                    visibleEnd--;
                }

                var count = visibleEnd - start;
                lines.Add(new Line(paragraph.GetText(start, count), paragraph.Measure(start, count, measure.Size, measure.Spacing)));
                start = end;
                while (start < glyphs.Count && glyphs[start].IsWhiteSpace)
                {
                    start++;
                }
            }
        }

        return lines;
    }

    private static int FindLineEnd(ShapedText text, int start, Measure measure, double width, bool canBreakWords, ref bool hasOverflow)
    {
        var glyphs = text.Glyphs;
        var lineWidth = 0d;
        var lastBreak = -1;
        for (var index = start; index < glyphs.Count; index++)
        {
            if (glyphs[index].IsWhiteSpace)
            {
                lastBreak = index;
            }

            lineWidth += (glyphs[index].Advance * measure.Size) + (index > start ? measure.Spacing : 0);
            if (lineWidth <= width + FitTolerance || glyphs[index].IsWhiteSpace)
            {
                continue;
            }

            if (lastBreak > start)
            {
                return lastBreak + 1;
            }

            if (canBreakWords)
            {
                return Math.Max(start + 1, index);
            }

            hasOverflow = true;
        }

        return glyphs.Count;
    }

    private Line AddEllipsis(Line line, LabelElement element, Measure measure, double width)
    {
        var text = line.Text.TrimEnd();
        while (true)
        {
            var candidate = shaper.Shape(text + Ellipsis, element.FontFamily, element.IsBold, element.IsItalic);
            var candidateWidth = candidate.Measure(measure.Size, measure.Spacing);
            if (candidateWidth <= width + FitTolerance || text.Length == 0)
            {
                return new Line(candidate.Text, candidateWidth);
            }

            // Remove um caractere completo, inclusive quando ele ocupa duas posições (emojis).
            var length = text.Length - (text.Length > 1 && char.IsLowSurrogate(text[^1]) ? 2 : 1);
            text = text[..length].TrimEnd();
        }
    }

    private readonly record struct Line(string Text, double Width);

    private readonly record struct Measure(double Size, double Spacing);
}
