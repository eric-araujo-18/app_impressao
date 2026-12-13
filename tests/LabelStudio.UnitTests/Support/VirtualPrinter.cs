using System.Globalization;
using System.Text;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Enums;

namespace LabelStudio.UnitTests.Support;

/// <summary>Etiqueta "impressa" por um interpretador de comandos.</summary>
internal sealed record VirtualLabel(MonochromeBitmap Bitmap, int Quantity);

/// <summary>Leitura sequencial de um fluxo com comandos em ASCII e dados binários.</summary>
internal sealed class CommandReader(byte[] data)
{
    public int Position { get; private set; }

    public bool IsAtEnd => Position >= data.Length;

    public char Peek() => (char)data[Position];

    public char ReadChar() => (char)data[Position++];

    public string ReadUntil(Func<char, bool> isEnd)
    {
        var text = new StringBuilder();
        while (!IsAtEnd && !isEnd(Peek()))
        {
            text.Append(ReadChar());
        }

        return text.ToString();
    }

    public byte[] ReadBytes(int count)
    {
        var bytes = data.AsSpan(Position, count).ToArray();
        Position += count;
        return bytes;
    }
}

/// <summary>Desenha códigos e imagens em uma etiqueta virtual.</summary>
internal static class VirtualPrinter
{
    public static int[] ParseNumbers(string text) =>
        [.. text.Split(',').Select(part => int.TryParse(part, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : 0)];

    public static void DrawBars(MonochromeBitmap label, string modules, int x, int y, int moduleDots, int height, LabelOrientation rotation)
    {
        var bars = new MonochromeBitmap(modules.Length * moduleDots, height);
        for (var index = 0; index < modules.Length; index++)
        {
            if (modules[index] == '1')
            {
                bars.Fill(new DotRect(index * moduleDots, 0, moduleDots, height));
            }
        }

        label.Draw(bars.Rotate(rotation), x, y);
    }

    public static void DrawGraphic(MonochromeBitmap label, byte[] data, int x, int y, int stride, bool oneIsBlack)
    {
        for (var index = 0; index < data.Length; index++)
        {
            for (var bit = 0; bit < 8; bit++)
            {
                if (((data[index] >> (7 - bit)) & 1) == 1 == oneIsBlack)
                {
                    label[x + ((index % stride) * 8) + bit, y + (index / stride)] = true;
                }
            }
        }
    }
}
