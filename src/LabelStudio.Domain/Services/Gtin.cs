namespace LabelStudio.Domain.Services;

/// <summary>Números GS1 (EAN-13, EAN-8, UPC-A e GTIN-14), que só a GS1 atribui: o sistema confere, mas nunca inventa.</summary>
public static class Gtin
{
    /// <summary>Quantidades de números usadas por códigos oficiais.</summary>
    public static bool HasGtinLength(string value) =>
        value is { Length: 8 or 12 or 13 or 14 } && value.All(char.IsAsciiDigit);

    /// <summary>Calcula o dígito verificador (módulo 10) de um número ainda sem ele.</summary>
    /// <exception cref="ArgumentException">O texto contém algo diferente de dígitos.</exception>
    public static char ComputeCheckDigit(string digits)
    {
        ArgumentException.ThrowIfNullOrEmpty(digits);
        var sum = 0;
        for (var index = 0; index < digits.Length; index++)
        {
            var character = digits[index];
            if (!char.IsAsciiDigit(character))
            {
                throw new ArgumentException("O número deve conter apenas dígitos.", nameof(digits));
            }

            // Os pesos 3 e 1 se alternam a partir da direita, portanto valem para qualquer tamanho.
            var isWeightedByThree = (digits.Length - index) % 2 == 1;
            sum += (character - '0') * (isWeightedByThree ? 3 : 1);
        }

        return (char)('0' + ((10 - (sum % 10)) % 10));
    }

    /// <summary>Confere um número que já inclui o dígito verificador.</summary>
    public static bool IsValid(string digits) =>
        digits.Length > 1 && digits.All(char.IsAsciiDigit) && ComputeCheckDigit(digits[..^1]) == digits[^1];
}
