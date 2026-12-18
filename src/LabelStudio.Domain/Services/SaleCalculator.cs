using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Services;

/// <summary>Totais e limite de desconto de uma venda.</summary>
public static class SaleCalculator
{
    /// <summary>Código do problema que uma autorização resolve.</summary>
    public const string LimitIssue = "sale.discount.limit";

    /// <summary>Calcula os itens e rateia entre eles, em centavos, o desconto dado sobre o total.</summary>
    public static SaleTotals Calculate(IReadOnlyList<SaleLine> lines, Discount saleDiscount)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(saleDiscount);
        var discounts = lines.Select(line => line.Discount.GetAmount(line.Charged)).ToList();
        var remaining = lines.Select((line, index) => line.Charged - discounts[index]).ToList();
        var shares = Money.Allocate(saleDiscount.GetAmount(remaining.Sum()), remaining);
        return new SaleTotals(
            [.. lines.Select((line, index) => new SaleLineTotals(line.Gross, line.Gross - line.Charged, discounts[index], shares[index]))]);
    }

    /// <summary>
    /// Confere os descontos do operador. O limite vale para cada item e para a venda inteira, de modo que somar um desconto no item e
    /// outro no total não serve para ultrapassá-lo. Preço promocional não conta: foi decidido no cadastro.
    /// </summary>
    /// <param name="lines">Itens.</param>
    /// <param name="saleDiscount">Desconto sobre o total.</param>
    /// <param name="maxPercent">Limite configurado, de 0 a 100.</param>
    public static IReadOnlyList<ValidationIssue> CheckDiscounts(IReadOnlyList<SaleLine> lines, Discount saleDiscount, decimal maxPercent)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(saleDiscount);
        var issues = new List<ValidationIssue>();
        foreach (var line in lines)
        {
            AddInvalid(issues, line.Discount, line.Charged);
        }

        AddInvalid(issues, saleDiscount, Calculate(lines, Discount.None).Total);
        if (issues.Count > 0)
        {
            return issues;
        }

        var totals = Calculate(lines, saleDiscount);
        var limits = lines.Select(line => Money.Round(line.Charged * maxPercent / 100)).ToList();
        var isLineOver = lines.Where((line, index) => line.Discount.GetAmount(line.Charged) > limits[index]).Any();

        // O arredondamento de cada item pode somar alguns centavos a mais que o do total: vale o maior dos dois.
        var totalLimit = Math.Max(limits.Sum(), Money.Round(lines.Sum(line => line.Charged) * maxPercent / 100));
        if (isLineOver || totals.ItemDiscount + totals.SaleDiscount > totalLimit)
        {
            issues.Add(ValidationIssue.Error(
                LimitIssue, $"O desconto passa do limite de {BrazilianFormat.Percent(maxPercent)} definido em Configurações."));
        }

        return issues;
    }

    private static void AddInvalid(List<ValidationIssue> issues, Discount discount, decimal basis)
    {
        if (discount.Value < 0)
        {
            issues.Add(ValidationIssue.Error("sale.discount.negative", "O desconto não pode ser negativo."));
        }
        else if (discount.Kind == DiscountKind.Percent ? discount.Value > 100 : discount.Value > basis)
        {
            issues.Add(ValidationIssue.Error("sale.discount.excessive", "O desconto não pode ser maior que o valor."));
        }
    }
}
