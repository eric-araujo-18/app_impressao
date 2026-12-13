using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Application.Interfaces.Barcodes;

/// <summary>Resultado da validação de um valor para uma simbologia.</summary>
/// <param name="IsValid">Indica se o valor pode ser codificado.</param>
/// <param name="NormalizedValue">Valor final, com o dígito verificador calculado quando ele foi omitido.</param>
/// <param name="Message">Explicação do problema em linguagem simples; vazia quando o valor é válido.</param>
public sealed record BarcodeValidation(bool IsValid, string NormalizedValue, string Message);

/// <summary>Símbolo gerado ou o motivo de não ter sido possível gerá-lo.</summary>
public sealed record BarcodeEncodingResult(BarcodeSymbol? Symbol, BarcodeValidation Validation);

/// <summary>Valida e codifica valores em códigos de barras.</summary>
public interface IBarcodeEncoder
{
    BarcodeValidation Validate(BarcodeSymbology symbology, string value);

    BarcodeEncodingResult Encode(BarcodeSymbology symbology, string value);

    /// <summary>Simbologia concreta que será usada para o valor, resolvendo a escolha automática.</summary>
    BarcodeSymbology Resolve(BarcodeSymbology symbology, string value);
}
