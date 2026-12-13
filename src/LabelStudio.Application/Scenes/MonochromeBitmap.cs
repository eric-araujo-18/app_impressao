using LabelStudio.Domain.Enums;

namespace LabelStudio.Application.Scenes;

/// <summary>
/// Imagem de 1 bit por ponto, exatamente o que uma cabeça térmica consegue imprimir.
/// Cada linha ocupa bytes inteiros, com o ponto mais à esquerda no bit mais significativo; 1 é preto.
/// </summary>
public sealed class MonochromeBitmap
{
    private readonly byte[] _data;

    public MonochromeBitmap(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        Width = width;
        Height = height;
        Stride = (width + 7) / 8;
        _data = new byte[checked(Stride * height)];
    }

    public int Width { get; }

    public int Height { get; }

    /// <summary>Bytes por linha.</summary>
    public int Stride { get; }

    public ReadOnlySpan<byte> Data => _data;

    public bool this[int x, int y]
    {
        get => (uint)x < (uint)Width && (uint)y < (uint)Height && (_data[(y * Stride) + (x >> 3)] & (0x80 >> (x & 7))) != 0;
        set
        {
            if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
            {
                return;
            }

            ref var cell = ref _data[(y * Stride) + (x >> 3)];
            var mask = (byte)(0x80 >> (x & 7));
            cell = value ? (byte)(cell | mask) : (byte)(cell & ~mask);
        }
    }

    public ReadOnlySpan<byte> GetRow(int y) => _data.AsSpan(y * Stride, Stride);

    /// <summary>Preenche um retângulo; a parte fora da imagem é ignorada.</summary>
    public void Fill(DotRect area, bool black = true)
    {
        var clipped = area.Intersect(new DotRect(0, 0, Width, Height));
        if (clipped.IsEmpty)
        {
            return;
        }

        for (var y = clipped.Y; y < clipped.Bottom; y++)
        {
            var row = _data.AsSpan(y * Stride, Stride);
            var x = clipped.X;
            while (x < clipped.Right)
            {
                if ((x & 7) == 0 && clipped.Right - x >= 8)
                {
                    row[x >> 3] = black ? (byte)0xFF : (byte)0;
                    x += 8;
                    continue;
                }

                var mask = (byte)(0x80 >> (x & 7));
                row[x >> 3] = black ? (byte)(row[x >> 3] | mask) : (byte)(row[x >> 3] & ~mask);
                x++;
            }
        }
    }

    /// <summary>Pinta os pontos pretos da origem com a cor indicada, sem alterar os demais.</summary>
    public void Draw(MonochromeBitmap source, int left, int top, bool black = true)
    {
        ArgumentNullException.ThrowIfNull(source);
        for (var y = 0; y < source.Height; y++)
        {
            for (var x = 0; x < source.Width; x++)
            {
                if (source[x, y])
                {
                    this[left + x, top + y] = black;
                }
            }
        }
    }

    /// <summary>Gira a imagem em passos exatos de 90 graus, no sentido horário, sem reamostrar.</summary>
    public MonochromeBitmap Rotate(LabelOrientation rotation)
    {
        if (rotation == LabelOrientation.Normal)
        {
            return this;
        }

        var sideways = rotation is LabelOrientation.Rotated90 or LabelOrientation.Rotated270;
        var result = sideways ? new MonochromeBitmap(Height, Width) : new MonochromeBitmap(Width, Height);
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                if (!this[x, y])
                {
                    continue;
                }

                var (targetX, targetY) = rotation switch
                {
                    LabelOrientation.Rotated90 => (Height - 1 - y, x),
                    LabelOrientation.Rotated180 => (Width - 1 - x, Height - 1 - y),
                    _ => (y, Width - 1 - x),
                };
                result[targetX, targetY] = true;
            }
        }

        return result;
    }

    /// <summary>Menor área que contém todos os pontos pretos; vazia quando a imagem está em branco.</summary>
    public DotRect GetInkBounds()
    {
        int left = Width, top = Height, right = -1, bottom = -1;
        for (var y = 0; y < Height; y++)
        {
            var row = GetRow(y);
            var first = row.IndexOfAnyExcept((byte)0);
            if (first < 0)
            {
                continue;
            }

            var last = row.LastIndexOfAnyExcept((byte)0);
            top = Math.Min(top, y);
            bottom = y;
            left = Math.Min(left, (first * 8) + System.Numerics.BitOperations.LeadingZeroCount((uint)row[first] << 24));
            right = Math.Max(right, (last * 8) + 7 - System.Numerics.BitOperations.TrailingZeroCount(row[last]));
        }

        return right < 0 ? default : new DotRect(left, top, right - left + 1, bottom - top + 1);
    }

    /// <summary>Copia uma área; o que estiver fora da imagem original fica branco.</summary>
    public MonochromeBitmap Crop(DotRect area)
    {
        var result = new MonochromeBitmap(area.Width, area.Height);
        for (var y = 0; y < area.Height; y++)
        {
            for (var x = 0; x < area.Width; x++)
            {
                if (this[area.X + x, area.Y + y])
                {
                    result[x, y] = true;
                }
            }
        }

        return result;
    }

    public int CountBlackDots()
    {
        var count = 0;
        foreach (var cell in _data)
        {
            count += System.Numerics.BitOperations.PopCount(cell);
        }

        return count;
    }

    public bool HasSameContent(MonochromeBitmap other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Width == other.Width && Height == other.Height && _data.AsSpan().SequenceEqual(other._data);
    }
}
