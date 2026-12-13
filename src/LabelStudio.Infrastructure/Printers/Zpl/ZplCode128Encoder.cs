using System.Globalization;
using System.Text;

namespace LabelStudio.Infrastructure.Printers.Zpl;

/// <summary>
/// Escreve um símbolo CODE 128 para o comando ^BC escolhendo explicitamente os conjuntos de caracteres. O modo automático
/// da impressora poderia gerar um símbolo com outra largura, diferente da mostrada na tela.
/// </summary>
internal static class ZplCode128Encoder
{
    private const int StartB = 104;
    private const int StartC = 105;
    private const int CodeC = 99;
    private const int CodeB = 100;
    private const int LastPrintableB = 94;

    /// <summary>Converte os valores do símbolo no texto de ^FD.</summary>
    /// <returns>Falso quando o símbolo usa recursos sem representação confiável (conjunto A e funções especiais).</returns>
    public static bool TryEncode(IReadOnlyList<int> codewords, out string fieldData)
    {
        fieldData = string.Empty;
        if (codewords.Count < 2 || codewords[0] is not (StartB or StartC))
        {
            return false;
        }

        var isSetC = codewords[0] == StartC;
        var result = new StringBuilder(isSetC ? ">;" : ">:");
        foreach (var value in codewords.Skip(1))
        {
            if (isSetC)
            {
                switch (value)
                {
                    case < CodeB:
                        result.Append(value.ToString("00", CultureInfo.InvariantCulture));
                        break;
                    case CodeB:
                        result.Append(">6");
                        isSetC = false;
                        break;
                    default:
                        return false;
                }
            }
            else
            {
                switch (value)
                {
                    case <= LastPrintableB:
                        AppendPrintable(result, (char)(' ' + value));
                        break;
                    case CodeC:
                        result.Append(">5");
                        isSetC = true;
                        break;
                    default:
                        return false;
                }
            }
        }

        fieldData = result.ToString();
        return true;
    }

    /// <summary>Quatro caracteres têm significado próprio em ZPL e são escritos com os códigos da referência.</summary>
    private static void AppendPrintable(StringBuilder result, char character) => result.Append(character switch
    {
        '^' => "><",
        '>' => ">0",
        '~' => ">=",
        _ => character.ToString(),
    });
}
