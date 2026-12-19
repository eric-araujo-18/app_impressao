using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.Controls;

namespace StockManager.Desktop.ViewModels;

/// <summary>Textos e cores comuns às telas de vendas e à ficha do cliente.</summary>
public static class SaleText
{
    /// <summary>Data e hora locais de um registro gravado em UTC, como "14/12/2026 15:42".</summary>
    public static string Moment(DateTime utc) => ToLocal(utc).ToString("dd/MM/yyyy HH:mm", MeasurementText.Culture);

    /// <summary>Dia local de um registro gravado em UTC.</summary>
    public static string Day(DateTime utc) => ToLocal(utc).ToString("dd/MM/yyyy", MeasurementText.Culture);

    /// <summary>Quantidade com a unidade quando ela é medida, como "2" ou "1,5 m".</summary>
    public static string Quantity(decimal quantity, MeasureUnit unit) =>
        unit.AllowsFractions() ? $"{BrazilianFormat.Quantity(quantity)} {unit.ToAbbreviation()}" : BrazilianFormat.Quantity(quantity);

    /// <summary>Quantidade e descrição, como "2 × Camiseta básica · P · Preta".</summary>
    public static string Item(SaleItem item, decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(item);
        return $"{Quantity(quantity, item.Unit)} × {item.Description}";
    }

    /// <summary>Modalidade com os complementos informados, como "Cartão de crédito em 3 parcelas".</summary>
    public static string Method(SalePayment payment)
    {
        ArgumentNullException.ThrowIfNull(payment);
        var name = payment switch
        {
            { IsInstallment: true } => $"{payment.Method.ToDisplayName()}, parcela {payment.InstallmentText}",
            { Installments: > 1 and var count } => $"{payment.Method.ToDisplayName()} em {count} parcelas",
            _ => payment.Method.ToDisplayName(),
        };
        List<string> parts = [name];
        if (payment.DueDate is { } due)
        {
            parts.Add($"vence em {BrazilianFormat.Date(due)}");
        }

        if (payment.Reference.Length > 0)
        {
            parts.Add(payment.Reference);
        }

        return string.Join(" · ", parts);
    }

    /// <summary>Formas de pagamento da venda numa linha; o carnê aparece uma vez, com as parcelas.</summary>
    public static string Payments(Sale sale)
    {
        ArgumentNullException.ThrowIfNull(sale);
        return string.Join("; ", sale.Payments
            .Where(payment => payment.InstallmentNumber is null or 1)
            .Select(payment => payment.IsInstallment
                ? $"{payment.Method.ToDisplayName()} em {payment.Installments}x, {BrazilianFormat.Money(sale.Payments.Where(part => part.IsInstallment && part.Installments == payment.Installments).Sum(part => part.Amount))}"
                : $"{Method(payment)}, {BrazilianFormat.Money(payment.Amount)}"));
    }

    public static BadgeTone Tone(SaleStatus status) => status switch
    {
        SaleStatus.Completed => BadgeTone.Success,
        SaleStatus.Cancelled => BadgeTone.Danger,
        _ => BadgeTone.Info,
    };

    public static BadgeTone Tone(PaymentStatus status) => status switch
    {
        PaymentStatus.Paid => BadgeTone.Success,
        PaymentStatus.Cancelled => BadgeTone.Neutral,
        _ => BadgeTone.Warning,
    };

    private static DateTime ToLocal(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime();
}
