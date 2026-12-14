using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Services;

/// <summary>Resultado do encaixe magnético durante o arraste.</summary>
/// <param name="Box">Caixa ajustada.</param>
/// <param name="GuideX">Linha-guia vertical em milímetros, quando houve encaixe horizontal.</param>
/// <param name="GuideY">Linha-guia horizontal em milímetros, quando houve encaixe vertical.</param>
public sealed record SnapResult(RectMm Box, double? GuideX, double? GuideY);

/// <summary>Posições que atraem os elementos: bordas, margens e centro da etiqueta e as bordas dos demais elementos.</summary>
public sealed record SnapLines(IReadOnlyList<double> X, IReadOnlyList<double> Y);

/// <summary>Aproxima um elemento arrastado das margens, do centro da etiqueta e das bordas dos outros elementos.</summary>
public static class SnapCalculator
{
    public static SnapLines GetLines(SizeMm label, Margins margins, IEnumerable<RectMm> others)
    {
        ArgumentNullException.ThrowIfNull(others);
        var content = margins.GetContentArea(label);
        List<double> xLines = [0, content.X, label.Width / 2, content.Right, label.Width];
        List<double> yLines = [0, content.Y, label.Height / 2, content.Bottom, label.Height];
        foreach (var other in others)
        {
            xLines.AddRange([other.X, other.CenterX, other.Right]);
            yLines.AddRange([other.Y, other.CenterY, other.Bottom]);
        }

        return new SnapLines(xLines, yLines);
    }

    /// <summary>Encaixa uma caixa que está sendo movida, sem mudar o tamanho dela.</summary>
    public static SnapResult Snap(RectMm moving, SizeMm label, Margins margins, IEnumerable<RectMm> others, double thresholdMm)
    {
        var lines = GetLines(label, margins, others);
        var (shiftX, guideX) = FindShift([moving.X, moving.CenterX, moving.Right], lines.X, thresholdMm);
        var (shiftY, guideY) = FindShift([moving.Y, moving.CenterY, moving.Bottom], lines.Y, thresholdMm);
        return new SnapResult(moving with { X = moving.X + shiftX, Y = moving.Y + shiftY }, guideX, guideY);
    }

    /// <summary>Deslocamento que leva a âncora mais próxima até uma linha; zero e nulo quando nenhuma está ao alcance.</summary>
    public static (double Shift, double? Guide) FindShift(
        ReadOnlySpan<double> anchors,
        IReadOnlyList<double> lines,
        double threshold)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var best = double.MaxValue;
        double shift = 0;
        double? guide = null;
        foreach (var line in lines)
        {
            foreach (var anchor in anchors)
            {
                var distance = line - anchor;
                if (Math.Abs(distance) <= threshold && Math.Abs(distance) < best)
                {
                    best = Math.Abs(distance);
                    shift = distance;
                    guide = line;
                }
            }
        }

        return (shift, guide);
    }
}
