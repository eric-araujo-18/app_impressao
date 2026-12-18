using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace LabelStudio.Presentation.Controls;

/// <summary>Conversão das medidas, sempre guardadas em milímetros, para a unidade escolhida pelo usuário.</summary>
public static class LengthUnits
{
    public static double FromMillimeters(double value, LengthUnit unit) => value / GetMillimeters(unit);

    public static double ToMillimeters(double value, LengthUnit unit) => value * GetMillimeters(unit);

    public static double GetMillimeters(LengthUnit unit) => unit switch
    {
        LengthUnit.Centimeter => 10,
        LengthUnit.Inch => 25.4,
        _ => 1,
    };

    public static string GetSuffix(LengthUnit unit) => unit switch
    {
        LengthUnit.Centimeter => "cm",
        LengthUnit.Inch => "pol",
        _ => "mm",
    };

    public static int GetDecimals(LengthUnit unit) => unit == LengthUnit.Millimeter ? 2 : 3;

    /// <summary>Formata um tamanho na unidade escolhida, como "5 × 3 cm".</summary>
    public static string FormatSize(double width, double height, LengthUnit unit) =>
        $"{Format(width, unit)} × {Format(height, unit)} {GetSuffix(unit)}";

    public static string FormatLength(double value, LengthUnit unit) => $"{Format(value, unit)} {GetSuffix(unit)}";

    private static string Format(double value, LengthUnit unit) =>
        FromMillimeters(value, unit).ToString(unit == LengthUnit.Millimeter ? "0.##" : "0.###", MeasurementText.Culture);
}
