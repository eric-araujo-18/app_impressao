using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Services;

/// <summary>Alça usada para redimensionar um elemento.</summary>
public enum ResizeHandle
{
    TopLeft,
    Top,
    TopRight,
    Right,
    BottomRight,
    Bottom,
    BottomLeft,
    Left,
}

/// <summary>Caixa redimensionada e a escala aplicada ao conteúdo (1 quando só a caixa muda).</summary>
public readonly record struct ResizeResult(RectMm Bounds, double Scale);

/// <summary>Calcula o redimensionamento por alças, sem inverter a caixa nem ultrapassar os limites físicos da etiqueta.</summary>
public static class ElementResizer
{
    public static bool IsCorner(ResizeHandle handle) =>
        handle is ResizeHandle.TopLeft or ResizeHandle.TopRight or ResizeHandle.BottomRight or ResizeHandle.BottomLeft;

    public static bool MovesLeft(ResizeHandle handle) =>
        handle is ResizeHandle.TopLeft or ResizeHandle.Left or ResizeHandle.BottomLeft;

    public static bool MovesRight(ResizeHandle handle) =>
        handle is ResizeHandle.TopRight or ResizeHandle.Right or ResizeHandle.BottomRight;

    public static bool MovesTop(ResizeHandle handle) =>
        handle is ResizeHandle.TopLeft or ResizeHandle.Top or ResizeHandle.TopRight;

    public static bool MovesBottom(ResizeHandle handle) =>
        handle is ResizeHandle.BottomLeft or ResizeHandle.Bottom or ResizeHandle.BottomRight;

    /// <summary>Move livremente as bordas ligadas à alça.</summary>
    /// <param name="original">Caixa no início do arraste.</param>
    /// <param name="handle">Alça arrastada.</param>
    /// <param name="deltaX">Deslocamento horizontal desde o início, em milímetros.</param>
    /// <param name="deltaY">Deslocamento vertical desde o início, em milímetros.</param>
    /// <param name="label">Tamanho da etiqueta.</param>
    /// <param name="minimumSide">Menor lado aceito pelo elemento.</param>
    public static ResizeResult ResizeFreely(
        RectMm original,
        ResizeHandle handle,
        double deltaX,
        double deltaY,
        SizeMm label,
        double minimumSide)
    {
        var left = MovesLeft(handle) ? Limit(original.X + deltaX, 0, original.Right - minimumSide) : original.X;
        var right = MovesRight(handle) ? Limit(original.Right + deltaX, original.X + minimumSide, label.Width) : original.Right;
        var top = MovesTop(handle) ? Limit(original.Y + deltaY, 0, original.Bottom - minimumSide) : original.Y;
        var bottom = MovesBottom(handle) ? Limit(original.Bottom + deltaY, original.Y + minimumSide, label.Height) : original.Bottom;
        return new ResizeResult(new RectMm(left, top, right - left, bottom - top), 1);
    }

    /// <summary>
    /// Amplia ou reduz mantendo a proporção, com o canto oposto parado. Usado nos cantos dos textos, para que a letra cresça
    /// junto com a caixa.
    /// </summary>
    public static ResizeResult ResizeProportionally(
        RectMm original,
        ResizeHandle handle,
        double deltaX,
        double deltaY,
        SizeMm label,
        double minimumSide)
    {
        var growthX = MovesLeft(handle) ? -deltaX : deltaX;
        var growthY = MovesTop(handle) ? -deltaY : deltaY;

        // Projeção do movimento sobre a diagonal: o canto acompanha o ponteiro mesmo quando ele não anda exatamente nela.
        var diagonal = (original.Width * original.Width) + (original.Height * original.Height);
        var scale = 1 + (((growthX * original.Width) + (growthY * original.Height)) / diagonal);

        var availableWidth = MovesLeft(handle) ? original.Right : label.Width - original.X;
        var availableHeight = MovesTop(handle) ? original.Bottom : label.Height - original.Y;
        var maximum = Math.Min(availableWidth / original.Width, availableHeight / original.Height);
        var minimum = Math.Min(maximum, minimumSide / Math.Min(original.Width, original.Height));
        scale = Math.Clamp(scale, minimum, maximum);

        var width = original.Width * scale;
        var height = original.Height * scale;
        var bounds = new RectMm(
            MovesLeft(handle) ? original.Right - width : original.X,
            MovesTop(handle) ? original.Bottom - height : original.Y,
            width,
            height);
        return new ResizeResult(bounds, scale);
    }

    /// <summary>Como <see cref="Math.Clamp(double, double, double)"/>, mas aceita faixas vazias em caixas já no tamanho mínimo.</summary>
    private static double Limit(double value, double minimum, double maximum) =>
        Math.Max(Math.Min(value, Math.Max(minimum, maximum)), Math.Min(minimum, maximum));
}
