namespace LabelStudio.Domain.ValueObjects;

/// <summary>Tamanho físico em milímetros.</summary>
public readonly record struct SizeMm(double Width, double Height)
{
    public SizeMm Swap() => new(Height, Width);
}

/// <summary>Retângulo físico em milímetros, com origem no canto superior esquerdo.</summary>
public readonly record struct RectMm(double X, double Y, double Width, double Height)
{
    /// <summary>Folga para comparações, muito menor que um ponto de impressão (0,125 mm a 203 dpi).</summary>
    public const double Tolerance = 0.001;

    public double Right => X + Width;

    public double Bottom => Y + Height;

    public double CenterX => X + (Width / 2);

    public double CenterY => Y + (Height / 2);

    public static RectMm FromSize(SizeMm size) => new(0, 0, size.Width, size.Height);

    public bool Contains(RectMm other) =>
        other.X >= X - Tolerance
        && other.Y >= Y - Tolerance
        && other.Right <= Right + Tolerance
        && other.Bottom <= Bottom + Tolerance;

    public bool Contains(double x, double y) => x >= X && x <= Right && y >= Y && y <= Bottom;

    public bool Intersects(RectMm other) =>
        X < other.Right - Tolerance
        && other.X < Right - Tolerance
        && Y < other.Bottom - Tolerance
        && other.Y < Bottom - Tolerance;

    public RectMm Union(RectMm other)
    {
        var x = Math.Min(X, other.X);
        var y = Math.Min(Y, other.Y);
        return new RectMm(x, y, Math.Max(Right, other.Right) - x, Math.Max(Bottom, other.Bottom) - y);
    }

    /// <summary>
    /// Devolve o retângulo reposicionado (e, se preciso, reduzido) para caber inteiro dentro de <paramref name="bounds"/>.
    /// </summary>
    public RectMm FitInside(RectMm bounds)
    {
        var width = Math.Min(Width, bounds.Width);
        var height = Math.Min(Height, bounds.Height);
        var x = Math.Clamp(X, bounds.X, bounds.Right - width);
        var y = Math.Clamp(Y, bounds.Y, bounds.Bottom - height);
        return new RectMm(x, y, width, height);
    }
}

/// <summary>Margens internas em milímetros.</summary>
public readonly record struct Margins(double Left, double Top, double Right, double Bottom)
{
    public static Margins Uniform(double value) => new(value, value, value, value);

    /// <summary>Área útil que sobra depois de descontar as margens.</summary>
    public RectMm GetContentArea(SizeMm size) => new(
        Left,
        Top,
        Math.Max(0, size.Width - Left - Right),
        Math.Max(0, size.Height - Top - Bottom));
}
