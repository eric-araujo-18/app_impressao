namespace LabelStudio.Domain.Services;

/// <summary>
/// CPF e CNPJ. Desde julho de 2026 a Receita Federal emite CNPJ com letras nas doze primeiras posições; os dois verificadores
/// continuam numéricos e o cálculo usa o código ASCII menos 48, o que dá o mesmo resultado nos CNPJ só com números.
/// </summary>
public static class TaxDocument
{
    public const int CpfLength = 11;
    public const int CnpjLength = 14;

    /// <summary>Remove pontuação e passa as letras para maiúsculas.</summary>
    public static string Clean(string? value) =>
        string.IsNullOrEmpty(value) ? string.Empty : string.Concat(value.Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant();

    public static bool IsCpf(string? value)
    {
        var text = Clean(value);
        return text.Length == CpfLength
            && text.All(char.IsAsciiDigit)
            && !IsSingleCharacter(text)
            && HasCheckDigits(text, maxWeight: CpfLength);
    }

    public static bool IsCnpj(string? value)
    {
        var text = Clean(value);
        return text.Length == CnpjLength
            && text[^2..].All(char.IsAsciiDigit)
            && !IsSingleCharacter(text)
            && HasCheckDigits(text, maxWeight: 9);
    }

    /// <summary>Apresenta com a pontuação usual; textos de outro tamanho voltam como estão.</summary>
    public static string Format(string? value)
    {
        var text = Clean(value);
        return text.Length switch
        {
            CpfLength => $"{text[..3]}.{text[3..6]}.{text[6..9]}-{text[9..]}",
            CnpjLength => $"{text[..2]}.{text[2..5]}.{text[5..8]}/{text[8..12]}-{text[12..]}",
            _ => value ?? string.Empty,
        };
    }

    private static bool IsSingleCharacter(string text) => text.All(character => character == text[0]);

    private static bool HasCheckDigits(string text, int maxWeight)
    {
        var body = text[..^2];
        var first = ComputeCheckDigit(body, maxWeight);
        var second = ComputeCheckDigit(body + first, maxWeight);
        return text[^2] == first && text[^1] == second;
    }

    /// <summary>Módulo 11 com pesos de 2 até o máximo, da direita para a esquerda, recomeçando em 2.</summary>
    private static char ComputeCheckDigit(string text, int maxWeight)
    {
        var sum = 0;
        var weight = 2;
        for (var index = text.Length - 1; index >= 0; index--)
        {
            sum += (text[index] - '0') * weight;
            weight = weight == maxWeight ? 2 : weight + 1;
        }

        var remainder = sum % 11;
        return (char)('0' + (remainder < 2 ? 0 : 11 - remainder));
    }
}
