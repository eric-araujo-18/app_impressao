using System.Globalization;

namespace LabelStudio.Domain.Services;

/// <summary>Apresentação de dinheiro, quantidades, telefones e CEP no padrão brasileiro.</summary>
public static class BrazilianFormat
{
    private static CultureInfo Culture => MeasurementText.Culture;

    /// <summary>Valor com símbolo, como "R$ 1.234,50"; nulo vira traço.</summary>
    public static string Money(decimal? value) => value is { } amount
        ? (amount < 0 ? "-R$ " : "R$ ") + Math.Abs(amount).ToString("N2", Culture)
        : "—";

    /// <summary>Quantidade sem zeros à direita, como "12" ou "1,25".</summary>
    public static string Quantity(decimal value) => value.ToString("#,0.###", Culture);

    /// <summary>Quantidade com sinal, para movimentações.</summary>
    public static string SignedQuantity(decimal value) => (value > 0 ? "+" : string.Empty) + Quantity(value);

    /// <param name="value">Percentual de 0 a 100.</param>
    public static string Percent(decimal value) => value.ToString("0.##", Culture) + "%";

    public static string Date(DateOnly? value) => value?.ToString("dd/MM/yyyy", Culture) ?? string.Empty;

    /// <summary>Número de venda com zeros à esquerda.</summary>
    public static string SaleNumber(long number) => number.ToString("000000", CultureInfo.InvariantCulture);

    public static string Phone(string? value)
    {
        var digits = TextCleaner.Digits(value);
        return digits.Length switch
        {
            11 => $"({digits[..2]}) {digits[2..7]}-{digits[7..]}",
            10 => $"({digits[..2]}) {digits[2..6]}-{digits[6..]}",
            _ => value ?? string.Empty,
        };
    }

    public static string PostalCode(string? value)
    {
        var digits = TextCleaner.Digits(value);
        return digits.Length == 8 ? $"{digits[..5]}-{digits[5..]}" : value ?? string.Empty;
    }
}
