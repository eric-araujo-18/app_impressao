namespace LabelStudio.Barcode.Validators;

/// <summary>Dígito verificador GS1 (módulo 10), usado por EAN-13, EAN-8 e UPC-A.</summary>
public static class GtinCheckDigit
{
    /// <summary>Calcula o dígito para um número ainda sem verificador.</summary>
    /// <exception cref="ArgumentException">O texto contém algo diferente de dígitos.</exception>
    public static char Compute(string digits)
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
        digits.Length > 1 && digits.All(char.IsAsciiDigit) && Compute(digits[..^1]) == digits[^1];
}
