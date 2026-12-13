namespace LabelStudio.UnitTests.Support;

/// <summary>
/// Codificadores mínimos escritos a partir das especificações, sem ZXing, para representar o que o firmware da impressora
/// desenha ao receber um comando de código de barras.
/// </summary>
internal static class ReferenceBarcodes
{
    private static readonly string[] LeftOdd =
        ["0001101", "0011001", "0010011", "0111101", "0100011", "0110001", "0101111", "0111011", "0110111", "0001011"];

    private static readonly string[] Parities =
        ["LLLLLL", "LLGLGG", "LLGGLG", "LLGGGL", "LGLLGG", "LGGLLG", "LGGGLL", "LGLGLG", "LGLGGL", "LGGLGL"];

    private static readonly string[] Code128Widths = (
        "212222 222122 222221 121223 121322 131222 122213 122312 132212 221213 221312 231212 112232 122132 122231 113222 " +
        "123122 123221 223211 221132 221231 213212 223112 312131 311222 321122 321221 312212 322112 322211 212123 212321 " +
        "232121 111323 131123 131321 112313 132113 132311 211313 231113 231311 112133 112331 132131 113123 113321 133121 " +
        "313121 211331 231131 213113 213311 213131 311123 311321 331121 312113 312311 332111 314111 221411 431111 111224 " +
        "111422 121124 121421 141122 141221 112214 112412 122114 122411 142112 142211 241211 221114 413111 241112 134111 " +
        "111242 121142 121241 114212 124112 124211 411212 421112 421211 212141 214121 412121 111143 111341 131141 114113 " +
        "114311 411113 411311 113141 114131 311141 411131 211412 211214 211232").Split(' ');

    private const string Code39Alphabet = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-. $/+%*";

    // Cada número indica, em binário, quais dos nove elementos do caractere são largos (ISO/IEC 16388).
    private static readonly int[] Code39Wide =
    [
        0x034, 0x121, 0x061, 0x160, 0x031, 0x130, 0x070, 0x025, 0x124, 0x064, 0x109, 0x049, 0x148, 0x019, 0x118,
        0x058, 0x00D, 0x10C, 0x04C, 0x01C, 0x103, 0x043, 0x142, 0x013, 0x112, 0x052, 0x007, 0x106, 0x046, 0x016,
        0x181, 0x0C1, 0x1C0, 0x091, 0x190, 0x0D0, 0x085, 0x184, 0x0C4, 0x0A8, 0x0A2, 0x08A, 0x02A, 0x094,
    ];

    public static string Ean13(string twelveDigits)
    {
        var digits = twelveDigits + CheckDigit(twelveDigits);
        var parity = Parities[digits[0] - '0'];
        var left = string.Concat(digits[1..7].Select((digit, index) => parity[index] == 'L' ? L(digit) : G(digit)));
        return $"101{left}01010{string.Concat(digits[7..].Select(R))}101";
    }

    public static string Ean8(string sevenDigits)
    {
        var digits = sevenDigits + CheckDigit(sevenDigits);
        return $"101{string.Concat(digits[..4].Select(L))}01010{string.Concat(digits[4..].Select(R))}101";
    }

    public static string UpcA(string elevenDigits) => Ean13("0" + elevenDigits);

    public static string Code39(string text) =>
        string.Join('0', $"*{text}*".Select(character =>
        {
            var wide = Code39Wide[Code39Alphabet.IndexOf(character, StringComparison.Ordinal)];
            return string.Concat(Enumerable.Range(0, 9).Select(index =>
                new string(index % 2 == 0 ? '1' : '0', (wide & (0x100 >> index)) != 0 ? 2 : 1)));
        }));

    public static string Code128(IReadOnlyList<int> codewords)
    {
        var check = codewords.Select((value, index) => value * Math.Max(1, index)).Sum() % 103;
        return string.Concat(codewords.Append(check).Select(value => Expand(Code128Widths[value]))) + Expand("2331112");
    }

    private static string Expand(string widths) =>
        string.Concat(widths.Select((width, index) => new string(index % 2 == 0 ? '1' : '0', width - '0')));

    private static string L(char digit) => LeftOdd[digit - '0'];

    private static string R(char digit) => string.Concat(L(digit).Select(bit => bit == '1' ? '0' : '1'));

    private static string G(char digit) => string.Concat(R(digit).Reverse());

    private static int CheckDigit(string digits)
    {
        var sum = digits.Reverse().Select((digit, index) => (digit - '0') * (index % 2 == 0 ? 3 : 1)).Sum();
        return (10 - (sum % 10)) % 10;
    }
}
