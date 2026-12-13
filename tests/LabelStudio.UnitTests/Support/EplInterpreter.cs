using System.Globalization;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Enums;

namespace LabelStudio.UnitTests.Support;

/// <summary>Interpreta o subconjunto de EPL2/PPLB usado pelo aplicativo, conforme o manual de programação EPL2.</summary>
internal static class EplInterpreter
{
    public static IReadOnlyList<VirtualLabel> Print(byte[] data, int widthDots, int heightDots)
    {
        var reader = new CommandReader(data);
        var labels = new List<VirtualLabel>();
        var label = new MonochromeBitmap(widthDots, heightDots);
        while (!reader.IsAtEnd)
        {
            if (reader.Peek() == '\n')
            {
                reader.ReadChar();
                continue;
            }

            var name = reader.ReadChar().ToString();
            if ((name == "G" && reader.Peek() == 'W') || (name == "L" && reader.Peek() == 'O') || (name == "Z" && reader.Peek() == 'T'))
            {
                name += reader.ReadChar();
            }

            if (name == "GW")
            {
                ReadGraphic(reader, label);
                continue;
            }

            var parameters = reader.ReadUntil(character => character == '\n');
            switch (name)
            {
                case "N":
                    label = new MonochromeBitmap(widthDots, heightDots);
                    break;
                case "LO":
                    var line = VirtualPrinter.ParseNumbers(parameters);
                    label.Fill(new DotRect(line[0], line[1], line[2], line[3]));
                    break;
                case "B":
                    DrawBarcode(parameters, label);
                    break;
                case "P":
                    labels.Add(new VirtualLabel(label, int.Parse(parameters, CultureInfo.InvariantCulture)));
                    break;
                case "Q" or "q" or "R" or "ZT" or "S" or "D" or "O":
                    break;
                default:
                    Assert.Fail($"Comando EPL não previsto: {name}{parameters}");
                    break;
            }
        }

        return labels;
    }

    private static void ReadGraphic(CommandReader reader, MonochromeBitmap label)
    {
        var header = new int[4];
        for (var index = 0; index < header.Length; index++)
        {
            header[index] = int.Parse(reader.ReadUntil(character => character == ','), CultureInfo.InvariantCulture);
            reader.ReadChar();
        }

        Assert.Equal(0, header[0] % 8);
        VirtualPrinter.DrawGraphic(label, reader.ReadBytes(header[2] * header[3]), header[0], header[1], header[2], oneIsBlack: false);
    }

    private static void DrawBarcode(string parameters, MonochromeBitmap label)
    {
        var parts = parameters.Split(',', 9);
        Assert.Equal("0", parts[2]);
        Assert.Equal("N", parts[7]);
        var numbers = VirtualPrinter.ParseNumbers(string.Join(',', parts[..7]));
        var field = parts[8][1..^1].Replace("\\\"", "\"", StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal);
        var modules = parts[3] switch
        {
            "E30" => ReferenceBarcodes.Ean13(field),
            "E80" => ReferenceBarcodes.Ean8(field),
            "UA0" => ReferenceBarcodes.UpcA(field),
            "3" => ReferenceBarcodes.Code39(field),
            "1B" => ReferenceBarcodes.Code128([104, .. field.Select(character => character - ' ')]),
            "1C" => ReferenceBarcodes.Code128([105, .. field.Chunk(2).Select(pair => int.Parse(pair, NumberStyles.None, CultureInfo.InvariantCulture))]),
            _ => throw new InvalidOperationException($"Tipo de código não previsto: {parts[3]}"),
        };
        Assert.Equal(numbers[4] * 2, numbers[5]);
        VirtualPrinter.DrawBars(label, modules, numbers[0], numbers[1], numbers[4], numbers[6], LabelOrientation.Normal);
    }
}
