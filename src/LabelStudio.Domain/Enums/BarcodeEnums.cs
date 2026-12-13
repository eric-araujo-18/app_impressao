namespace LabelStudio.Domain.Enums;

/// <summary>Simbologias de código de barras suportadas.</summary>
public enum BarcodeSymbology
{
    /// <summary>EAN-13 quando o valor é um EAN-13 válido; nos demais casos, CODE 128.</summary>
    Automatic = 0,
    Code128 = 1,
    Code39 = 2,
    Ean13 = 3,
    Ean8 = 4,
    UpcA = 5,
}

/// <summary>De onde vem o valor codificado no código de barras.</summary>
public enum BarcodeDataSource
{
    /// <summary>Campo "código de barras" do produto ou valor digitado manualmente.</summary>
    BarcodeField = 0,

    /// <summary>Código interno do produto.</summary>
    ProductCode = 1,
}

public static class BarcodeSymbologyExtensions
{
    public static string ToDisplayName(this BarcodeSymbology symbology) => symbology switch
    {
        BarcodeSymbology.Automatic => "Automático",
        BarcodeSymbology.Code128 => "CODE 128",
        BarcodeSymbology.Code39 => "CODE 39",
        BarcodeSymbology.Ean13 => "EAN-13",
        BarcodeSymbology.Ean8 => "EAN-8",
        BarcodeSymbology.UpcA => "UPC-A",
        _ => symbology.ToString(),
    };
}
