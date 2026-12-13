using LabelStudio.Application.Interfaces.Barcodes;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Barcode.Validators;

/// <summary>Regras de conteúdo de cada simbologia, com mensagens para quem não conhece códigos de barras.</summary>
public static class BarcodeValueValidator
{
    /// <summary>Limite prático: acima disso o código não cabe em nenhuma etiqueta suportada.</summary>
    public const int MaxLength = 80;

    private const string Code39Characters = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-. $/+%";

    public static BarcodeValidation Validate(BarcodeSymbology symbology, string? value)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return Invalid(text, "Informe o valor do código de barras.");
        }

        if (text.Length > MaxLength)
        {
            return Invalid(text, $"O código de barras pode ter no máximo {MaxLength} caracteres.");
        }

        return symbology switch
        {
            BarcodeSymbology.Code128 => ValidateCode128(text),
            BarcodeSymbology.Code39 => ValidateCode39(text),
            BarcodeSymbology.Ean13 => ValidateGtin(text, 13, "EAN-13"),
            BarcodeSymbology.Ean8 => ValidateGtin(text, 8, "EAN-8"),
            BarcodeSymbology.UpcA => ValidateGtin(text, 12, "UPC-A"),
            _ => Invalid(text, "Tipo de código de barras desconhecido."),
        };
    }

    private static BarcodeValidation ValidateCode128(string text)
    {
        foreach (var character in text)
        {
            if (character is < ' ' or > '~')
            {
                return Invalid(text, $"O CODE 128 não aceita o caractere \"{character}\". Use letras sem acento, números e símbolos comuns.");
            }
        }

        return Valid(text);
    }

    private static BarcodeValidation ValidateCode39(string text)
    {
        foreach (var character in text)
        {
            if (char.IsAsciiLetterLower(character))
            {
                return Invalid(text, "O CODE 39 aceita apenas letras maiúsculas. Digite o código em maiúsculas ou use o CODE 128.");
            }

            if (!Code39Characters.Contains(character, StringComparison.Ordinal))
            {
                return Invalid(text, $"O CODE 39 não aceita o caractere \"{character}\". Use letras maiúsculas, números, espaço e - . $ / + %.");
            }
        }

        return Valid(text);
    }

    private static BarcodeValidation ValidateGtin(string text, int length, string name)
    {
        if (!text.All(char.IsAsciiDigit))
        {
            return Invalid(text, $"O {name} aceita apenas números.");
        }

        if (text.Length == length - 1)
        {
            return Valid(text + GtinCheckDigit.Compute(text));
        }

        if (text.Length != length)
        {
            return Invalid(
                text,
                $"O {name} precisa de {length} números (ou {length - 1}, e o último é calculado). Foram informados {text.Length}.");
        }

        var expected = GtinCheckDigit.Compute(text[..^1]);
        return expected == text[^1]
            ? Valid(text)
            : Invalid(text, $"O último número do {name} deveria ser {expected}, mas foi digitado {text[^1]}. Confira o código.");
    }

    private static BarcodeValidation Valid(string value) => new(true, value, string.Empty);

    private static BarcodeValidation Invalid(string value, string message) => new(false, value, message);
}
