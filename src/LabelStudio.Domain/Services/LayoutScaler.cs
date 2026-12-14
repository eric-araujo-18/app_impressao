using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Services;

/// <summary>
/// Adapta os elementos quando a etiqueta muda de tamanho, mantendo a proporção do desenho. A referência é a área dentro das
/// margens: quem respeitava a margem continua respeitando.
/// </summary>
public static class LayoutScaler
{
    /// <summary>Linhas até esta espessura são traços: ao redimensionar a etiqueta muda o comprimento, não a espessura.</summary>
    private const double MaxStrokeThicknessMm = 1.5;

    /// <summary>Devolve cópias dos elementos ajustadas à nova etiqueta.</summary>
    /// <param name="elements">Elementos no desenho atual.</param>
    /// <param name="from">Tamanho do desenho atual.</param>
    /// <param name="fromMargins">Margens do desenho atual.</param>
    /// <param name="to">Tamanho do novo desenho, que nenhum elemento ultrapassa.</param>
    /// <param name="toMargins">Margens do novo desenho.</param>
    public static IReadOnlyList<LabelElement> Scale(
        IReadOnlyList<LabelElement> elements, SizeMm from, Margins fromMargins, SizeMm to, Margins toMargins)
    {
        ArgumentNullException.ThrowIfNull(elements);
        var (oldArea, newArea) = (fromMargins.GetContentArea(from), toMargins.GetContentArea(to));
        var horizontal = new AxisScale(oldArea.X, oldArea.Width, newArea.X, newArea.Width);
        var vertical = new AxisScale(oldArea.Y, oldArea.Height, newArea.Y, newArea.Height);
        var wholeWidth = new AxisScale(0, from.Width, 0, to.Width);
        return [.. elements.Select(element => Scale(element, GetHorizontal(element), vertical, to))];

        // Barras estreitas demais não são lidas: as zonas de silêncio, nas pontas do código, podem ocupar a margem.
        AxisScale GetHorizontal(LabelElement element) =>
            element.Kind == ElementKind.Barcode && wholeWidth.Factor > horizontal.Factor ? wholeWidth : horizontal;
    }

    private static LabelElement Scale(LabelElement element, AxisScale horizontal, AxisScale vertical, SizeMm label)
    {
        var copy = element.Clone();
        if (horizontal.Factor > 0 && vertical.Factor > 0)
        {
            var isLine = element.Kind == ElementKind.Line;
            (copy.XMm, copy.WidthMm) = horizontal.Apply(element.XMm, element.WidthMm, isLine && element.WidthMm <= MaxStrokeThicknessMm);
            (copy.YMm, copy.HeightMm) = vertical.Apply(element.YMm, element.HeightMm, isLine && element.HeightMm <= MaxStrokeThicknessMm);
            copy.WidthMm = Math.Max(Math.Min(element.WidthMm, element.MinimumSideMm), copy.WidthMm);
            copy.HeightMm = Math.Max(Math.Min(element.HeightMm, element.MinimumSideMm), copy.HeightMm);
            copy.FontSizePt = ScaleFont(element.FontSizePt, Math.Min(horizontal.Factor, vertical.Factor));
        }

        copy.KeepInside(label);
        return copy;
    }

    /// <summary>Aplica a escala ao corpo da fonte, em passos de meio ponto e dentro dos limites aceitos.</summary>
    public static double ScaleFont(double sizePt, double scale) =>
        Math.Clamp(Math.Round(sizePt * scale * 2) / 2, LabelElement.MinFontSizePt, LabelElement.MaxFontSizePt);

    private static double Round(double value) => Math.Round(value, 2);

    /// <summary>Mudança de um intervalo para outro em um dos eixos. O fator é zero quando um dos intervalos não existe.</summary>
    private readonly record struct AxisScale(double From, double FromLength, double To, double ToLength)
    {
        public double Factor => FromLength > 0 && ToLength > 0 ? ToLength / FromLength : 0;

        /// <summary>Converte as duas pontas, e não o comprimento, para que o arredondamento não empurre o elemento além da margem.</summary>
        public (double Start, double Length) Apply(double start, double length, bool keepsLength)
        {
            var newStart = Round(To + ((start - From) * Factor));
            return (newStart, keepsLength ? length : Round(Round(To + ((start + length - From) * Factor)) - newStart));
        }
    }
}
