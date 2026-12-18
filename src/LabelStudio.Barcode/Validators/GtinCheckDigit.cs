using LabelStudio.Domain.Services;

namespace LabelStudio.Barcode.Validators;

/// <summary>Dígito verificador GS1 (módulo 10), usado por EAN-13, EAN-8 e UPC-A. O cálculo é o mesmo do cadastro de produtos.</summary>
public static class GtinCheckDigit
{
    /// <summary>Calcula o dígito para um número ainda sem verificador.</summary>
    /// <exception cref="ArgumentException">O texto contém algo diferente de dígitos.</exception>
    public static char Compute(string digits) => Gtin.ComputeCheckDigit(digits);

    /// <summary>Confere um número que já inclui o dígito verificador.</summary>
    public static bool IsValid(string digits) => Gtin.IsValid(digits);
}
