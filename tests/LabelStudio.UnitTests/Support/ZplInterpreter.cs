using System.Globalization;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Enums;

namespace LabelStudio.UnitTests.Support;

/// <summary>
/// Interpreta o subconjunto de ZPL II usado pelo aplicativo, conforme o guia de programação da linguagem. Qualquer comando
/// fora da lista conhecida falha o teste, para que nada novo seja enviado sem revisão.
/// </summary>
internal static class ZplInterpreter
{
    public static IReadOnlyList<VirtualLabel> Print(byte[] data, int heightDots)
    {
        var reader = new CommandReader(data);
        var labels = new List<VirtualLabel>();
        var width = 0;
        var state = new State(new MonochromeBitmap(1, 1));
        while (!reader.IsAtEnd)
        {
            var prefix = reader.ReadChar();
            if (prefix is '\r' or '\n')
            {
                continue;
            }

            Assert.True(prefix is '^' or '~', $"Esperado um comando na posição {reader.Position}, encontrado '{prefix}'.");
            var command = $"{prefix}{reader.ReadChar()}{reader.ReadChar()}";
            switch (command)
            {
                case "^XA":
                    state = new State(new MonochromeBitmap(Math.Max(1, width), heightDots));
                    break;
                case "^PW":
                    width = VirtualPrinter.ParseNumbers(ReadParameters(reader))[0];
                    break;
                case "^PQ":
                    state.Quantity = VirtualPrinter.ParseNumbers(ReadParameters(reader))[0];
                    break;
                case "^XZ":
                    if (state.Quantity > 0)
                    {
                        labels.Add(new VirtualLabel(state.Label, state.Quantity));
                    }

                    break;
                case "^GF":
                    ReadGraphic(reader, state);
                    break;
                case "^FS" or "^LH" or "^MT" or "^MN" or "^LL" or "~TA" or "^MM" or "^PR" or "~SD":
                    ReadParameters(reader);
                    break;
                default:
                    Draw(command, ReadParameters(reader), state);
                    break;
            }
        }

        return labels;
    }

    private static string ReadParameters(CommandReader reader) =>
        reader.ReadUntil(character => character is '^' or '~' or '\r' or '\n');

    private static void ReadGraphic(CommandReader reader, State state)
    {
        var format = reader.ReadChar();
        Assert.Equal(',', reader.ReadChar());
        var header = new int[3];
        for (var index = 0; index < header.Length; index++)
        {
            header[index] = int.Parse(reader.ReadUntil(character => character == ','), CultureInfo.InvariantCulture);
            reader.ReadChar();
        }

        Assert.Equal(header[0], header[1]);
        Assert.InRange(header[0], 1, 99_999);
        var data = format switch
        {
            'A' => Convert.FromHexString(new string([.. reader.ReadBytes(header[0] * 2).Select(value => (char)value)])),
            'B' => reader.ReadBytes(header[0]),
            _ => throw new InvalidOperationException($"Formato de imagem {format} não previsto."),
        };
        VirtualPrinter.DrawGraphic(state.Label, data, state.X, state.Y, header[2], oneIsBlack: true);
    }

    private static void Draw(string command, string parameters, State state)
    {
        switch (command)
        {
            case "^FO":
                var origin = VirtualPrinter.ParseNumbers(parameters);
                (state.X, state.Y) = (origin[0], origin[1]);
                break;
            case "^GB":
                DrawBox(VirtualPrinter.ParseNumbers(parameters), state);
                break;
            case "^BY":
                state.Module = VirtualPrinter.ParseNumbers(parameters)[0];
                Assert.Equal("2.0", parameters.Split(',')[1]);
                break;
            case "^BC" or "^B3" or "^BE" or "^B8" or "^BU":
                state.BarcodeCommand = command;
                state.BarcodeParameters = parameters.Split(',');
                break;
            case "^FD":
                DrawBarcode(parameters, state);
                break;
            default:
                Assert.Fail($"Comando ZPL não previsto: {command}{parameters}");
                break;
        }
    }

    private static void DrawBox(int[] numbers, State state)
    {
        var (width, height, thickness) = (numbers[0], numbers[1], numbers[2]);
        Assert.Equal(Math.Min(width, height), thickness);
        state.Label.Fill(new DotRect(state.X, state.Y, width, height));
    }

    private static void DrawBarcode(string field, State state)
    {
        // ^B3 tem o parâmetro do verificador antes da altura; nos demais a altura vem logo após a orientação.
        var parameters = state.BarcodeParameters;
        var height = int.Parse(parameters[state.BarcodeCommand == "^B3" ? 2 : 1], CultureInfo.InvariantCulture);
        Assert.All(parameters.Where((_, index) => index > 0 && index != Array.IndexOf(parameters, height.ToString(CultureInfo.InvariantCulture))), value => Assert.Equal("N", value));
        var rotation = parameters[0] switch
        {
            "N" => LabelOrientation.Normal,
            "R" => LabelOrientation.Rotated90,
            "I" => LabelOrientation.Rotated180,
            "B" => LabelOrientation.Rotated270,
            _ => throw new InvalidOperationException("Orientação desconhecida."),
        };
        var modules = state.BarcodeCommand switch
        {
            "^BE" => ReferenceBarcodes.Ean13(field),
            "^B8" => ReferenceBarcodes.Ean8(field),
            "^BU" => ReferenceBarcodes.UpcA(field),
            "^B3" => ReferenceBarcodes.Code39(field),
            _ => ReferenceBarcodes.Code128(ReadCode128(field)),
        };
        VirtualPrinter.DrawBars(state.Label, modules, state.X, state.Y, state.Module, height, rotation);
    }

    /// <summary>Códigos de invocação do comando ^BC: o sinal ">" seguido de um caractere.</summary>
    private static List<int> ReadCode128(string field)
    {
        var codewords = new List<int>();
        var isSetC = false;
        for (var index = 0; index < field.Length; index++)
        {
            if (field[index] == '>')
            {
                index++;
                switch (field[index])
                {
                    case ':':
                        codewords.Add(104);
                        break;
                    case ';':
                        codewords.Add(105);
                        isSetC = true;
                        break;
                    case '5':
                        codewords.Add(99);
                        isSetC = true;
                        break;
                    case '6':
                        codewords.Add(100);
                        isSetC = false;
                        break;
                    case '<':
                        codewords.Add('^' - ' ');
                        break;
                    case '0':
                        codewords.Add('>' - ' ');
                        break;
                    case '=':
                        codewords.Add('~' - ' ');
                        break;
                    default:
                        Assert.Fail($"Código de invocação desconhecido: >{field[index]}");
                        break;
                }
            }
            else if (isSetC)
            {
                codewords.Add(int.Parse(field.AsSpan(index, 2), NumberStyles.None, CultureInfo.InvariantCulture));
                index++;
            }
            else
            {
                codewords.Add(field[index] - ' ');
            }
        }

        return codewords;
    }

    private sealed class State(MonochromeBitmap label)
    {
        public MonochromeBitmap Label { get; } = label;

        public int X { get; set; }

        public int Y { get; set; }

        public int Module { get; set; } = 2;

        public int Quantity { get; set; }

        public string BarcodeCommand { get; set; } = string.Empty;

        public string[] BarcodeParameters { get; set; } = [];
    }
}
