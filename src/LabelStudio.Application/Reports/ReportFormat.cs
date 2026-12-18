using System.Globalization;
using LabelStudio.Application.Exchange;
using LabelStudio.Domain.Services;

namespace LabelStudio.Application.Reports;

/// <summary>Valores dos relatórios como aparecem na tela e na impressão, e como vão para a planilha.</summary>
public static class ReportFormat
{
    private static readonly CultureInfo Brazil = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Para ler: "R$ 1.234,50", "12,5%", "15/12/2026 14:30".</summary>
    public static string ForDisplay(ReportColumn column, object? value)
    {
        ArgumentNullException.ThrowIfNull(column);
        return value switch
        {
            null => string.Empty,
            string text => text,
            int count => count.ToString("N0", Brazil),
            DateOnly day => BrazilianFormat.Date(day),
            DateTime moment => moment.ToString("dd/MM/yyyy HH:mm", Brazil),
            decimal number => column.Kind switch
            {
                ReportColumnKind.Money => BrazilianFormat.Money(number),
                ReportColumnKind.Percent => BrazilianFormat.Percent(number),
                ReportColumnKind.SignedQuantity => BrazilianFormat.SignedQuantity(number),
                _ => BrazilianFormat.Quantity(number),
            },
            _ => Convert.ToString(value, Brazil) ?? string.Empty,
        };
    }

    /// <summary>Para o Excel somar: números sem símbolo de moeda nem separador de milhar.</summary>
    public static string ForSheet(ReportColumn column, object? value)
    {
        ArgumentNullException.ThrowIfNull(column);
        return value switch
        {
            null => string.Empty,
            string text => text,
            int count => count.ToString(CultureInfo.InvariantCulture),
            DateOnly day => CsvValues.Date(day),
            DateTime moment => moment.ToString("dd/MM/yyyy HH:mm", Brazil),
            decimal number when column.Kind == ReportColumnKind.Money => CsvValues.Money(number),
            decimal number => CsvValues.Quantity(number),
            _ => Convert.ToString(value, Brazil) ?? string.Empty,
        };
    }
}
