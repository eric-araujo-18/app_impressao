using System.Globalization;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>Define o texto que cada elemento apresenta para um conteúdo.</summary>
public static class ElementTextResolver
{
    /// <summary>Texto final do elemento, com prefixo; vazio quando o campo não foi preenchido.</summary>
    public static string GetText(LabelElement element, LabelContent content)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(content);
        var value = GetValue(element, content);
        return string.IsNullOrWhiteSpace(value) ? string.Empty : element.Prefix + value;
    }

    /// <summary>Texto de exemplo exibido no editor enquanto o campo está vazio.</summary>
    public static string GetPlaceholder(LabelElement element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.Kind switch
        {
            ElementKind.StoreName => "Nome da loja",
            ElementKind.ProductName => "Nome do produto",
            ElementKind.ProductCode => element.Prefix + "000000",
            ElementKind.Price => element.Prefix + "0,00",
            ElementKind.WholesalePrice => element.Prefix + "0,00",
            ElementKind.Size => element.Prefix + "M",
            ElementKind.Color => element.Prefix + "Cor",
            ElementKind.Brand => element.Prefix + "Marca",
            ElementKind.StaticText => "Texto livre",
            _ => string.Empty,
        };
    }

    /// <summary>Valor a codificar em um código de barras.</summary>
    public static string GetBarcodeValue(LabelElement element, LabelContent content)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(content);
        return (element.BarcodeSource == BarcodeDataSource.ProductCode ? content.ProductCode : content.Barcode).Trim();
    }

    /// <summary>Formata o preço no padrão brasileiro, sem o símbolo: "1.234,50".</summary>
    public static string FormatPrice(decimal price) => price.ToString("N2", MeasurementText.Culture);

    /// <summary>Interpreta um preço digitado, aceitando "1.234,50", "1234,5", "1234.50" e o prefixo "R$".</summary>
    /// <returns>Falso quando o texto não é um número; texto vazio resulta em preço nulo.</returns>
    public static bool TryParsePrice(string? text, out decimal? price)
    {
        price = null;
        var value = (text ?? string.Empty).Replace("R$", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
        if (value.Length == 0)
        {
            return true;
        }

        // Um único ponto sem vírgula, seguido de um ou dois dígitos, é separador decimal (teclado numérico, planilhas).
        var dot = value.IndexOf('.', StringComparison.Ordinal);
        var isInvariantDecimal = dot >= 0
            && dot == value.LastIndexOf('.')
            && !value.Contains(',', StringComparison.Ordinal)
            && value.Length - dot - 1 is 1 or 2;
        if (isInvariantDecimal)
        {
            value = value.Replace('.', ',');
        }

        const NumberStyles Styles = NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands | NumberStyles.AllowLeadingSign;
        if (!decimal.TryParse(value, Styles, MeasurementText.Culture, out var parsed))
        {
            return false;
        }

        price = Math.Round(parsed, 2, MidpointRounding.AwayFromZero);
        return true;
    }

    private static string GetValue(LabelElement element, LabelContent content) => element.Kind switch
    {
        ElementKind.StoreName => content.StoreName,
        ElementKind.ProductName => content.ProductName,
        ElementKind.ProductCode => content.ProductCode,
        ElementKind.Price => content.Price is { } price ? FormatPrice(price) : string.Empty,
        ElementKind.WholesalePrice => content.WholesalePrice is { } wholesale ? FormatPrice(wholesale) : string.Empty,
        ElementKind.Size => content.Size,
        ElementKind.Color => content.Color,
        ElementKind.Brand => content.Brand,
        ElementKind.StaticText => element.Text,
        _ => string.Empty,
    };
}
