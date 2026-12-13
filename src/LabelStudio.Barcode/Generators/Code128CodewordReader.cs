namespace LabelStudio.Barcode.Generators;

/// <summary>
/// Recupera os valores dos caracteres CODE 128 a partir das barras geradas. Com eles os comandos nativos escolhem os
/// mesmos conjuntos (A, B e C) e o símbolo impresso tem exatamente a largura mostrada no preview.
/// </summary>
internal static class Code128CodewordReader
{
    private const int ModulesPerCharacter = 11;
    private const int StopModules = 13;

    // Larguras de barra e espaço de cada valor, de 0 a 105 (ISO/IEC 15417).
    private static readonly string[] Patterns =
    [
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213",
        "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221", "223211", "221132",
        "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211",
        "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
        "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331",
        "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111",
        "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214",
        "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
        "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141",
        "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113", "411311", "113141",
        "114131", "311141", "411131", "211412", "211214", "211232",
    ];

    private static readonly Dictionary<int, int> ValuesByPattern = Patterns
        .Select((pattern, value) => (Bits: ToBits(pattern), Value: value))
        .ToDictionary(item => item.Bits, item => item.Value);

    /// <summary>Valores do início ao último dado, já conferidos pela verificação módulo 103.</summary>
    /// <exception cref="InvalidOperationException">As barras não formam um símbolo CODE 128 válido.</exception>
    public static IReadOnlyList<int> Read(ReadOnlySpan<bool> modules)
    {
        var characterModules = modules.Length - StopModules;
        if (characterModules < 3 * ModulesPerCharacter || characterModules % ModulesPerCharacter != 0)
        {
            throw new InvalidOperationException("Quantidade de módulos inesperada para CODE 128.");
        }

        var values = new List<int>(characterModules / ModulesPerCharacter);
        for (var start = 0; start < characterModules; start += ModulesPerCharacter)
        {
            var bits = 0;
            foreach (var module in modules.Slice(start, ModulesPerCharacter))
            {
                bits = (bits << 1) | (module ? 1 : 0);
            }

            values.Add(ValuesByPattern.TryGetValue(bits, out var value)
                ? value
                : throw new InvalidOperationException("Padrão de barras desconhecido em CODE 128."));
        }

        var check = values[^1];
        values.RemoveAt(values.Count - 1);
        return ComputeCheck(values) == check
            ? values
            : throw new InvalidOperationException("A verificação do CODE 128 não confere.");
    }

    private static int ComputeCheck(List<int> values)
    {
        var sum = values[0];
        for (var index = 1; index < values.Count; index++)
        {
            sum += values[index] * index;
        }

        return sum % 103;
    }

    private static int ToBits(string widths)
    {
        var bits = 0;
        var isBlack = true;
        foreach (var width in widths)
        {
            for (var count = width - '0'; count > 0; count--)
            {
                bits = (bits << 1) | (isBlack ? 1 : 0);
            }

            isBlack = !isBlack;
        }

        return bits;
    }
}
