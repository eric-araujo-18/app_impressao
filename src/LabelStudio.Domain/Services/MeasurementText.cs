using System.Globalization;

namespace LabelStudio.Domain.Services;

/// <summary>Formatação de medidas para mensagens, no padrão brasileiro.</summary>
public static class MeasurementText
{
    public static CultureInfo Culture { get; } = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Formata milímetros com no máximo duas casas decimais, como "102,5 mm".</summary>
    public static string Mm(double value) => value.ToString("0.##", Culture) + " mm";

    /// <summary>Formata um tamanho como "50 × 30 mm".</summary>
    public static string Size(double width, double height) =>
        $"{width.ToString("0.##", Culture)} × {height.ToString("0.##", Culture)} mm";
}
