using LabelStudio.Domain.Enums;

namespace LabelStudio.Application.Scenes;

/// <summary>Retângulo em pontos da impressora, com origem no canto superior esquerdo.</summary>
public readonly record struct DotRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;

    public bool IsEmpty => Width <= 0 || Height <= 0;

    public DotRect Offset(int deltaX, int deltaY) => new(X + deltaX, Y + deltaY, Width, Height);

    public bool Contains(DotRect other) =>
        other.X >= X && other.Y >= Y && other.Right <= Right && other.Bottom <= Bottom;

    public bool Intersects(DotRect other) =>
        X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;

    public DotRect Intersect(DotRect other)
    {
        var x = Math.Max(X, other.X);
        var y = Math.Max(Y, other.Y);
        return new DotRect(x, y, Math.Max(0, Math.Min(Right, other.Right) - x), Math.Max(0, Math.Min(Bottom, other.Bottom) - y));
    }

    public DotRect Union(DotRect other)
    {
        if (IsEmpty)
        {
            return other;
        }

        if (other.IsEmpty)
        {
            return this;
        }

        var x = Math.Min(X, other.X);
        var y = Math.Min(Y, other.Y);
        return new DotRect(x, y, Math.Max(Right, other.Right) - x, Math.Max(Bottom, other.Bottom) - y);
    }

    /// <summary>
    /// Converte um retângulo expresso no sentido de leitura de uma área para a posição física dela,
    /// aplicando o giro no sentido horário. <c>this</c> é a área física que contém o conteúdo girado.
    /// </summary>
    public DotRect MapRotated(DotRect local, LabelOrientation rotation) => rotation switch
    {
        LabelOrientation.Rotated90 => new DotRect(Right - local.Bottom, Y + local.X, local.Height, local.Width),
        LabelOrientation.Rotated180 => new DotRect(Right - local.Right, Bottom - local.Bottom, local.Width, local.Height),
        LabelOrientation.Rotated270 => new DotRect(X + local.Y, Bottom - local.Right, local.Height, local.Width),
        _ => local.Offset(X, Y),
    };
}
