using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace StockManager.UnitTests;

/// <summary>Arredondamento, rateio, descontos e o limite deles.</summary>
public sealed class MoneyTests
{
    private static SaleLine Line(decimal quantity, decimal price, Discount? discount = null, decimal? promotional = null) =>
        new(quantity, price, promotional ?? price, discount ?? Discount.None);

    [Theory]
    [InlineData(1.005, 1.01)]
    [InlineData(1.004, 1.00)]
    [InlineData(2.675, 2.68)]
    public void Meio_centavo_sobe(decimal value, decimal expected) => Assert.Equal(expected, Money.Round(value));

    [Fact]
    public void Rateio_soma_exatamente_o_total_e_respeita_os_pesos()
    {
        Assert.Equal([3.34m, 3.33m, 3.33m], Money.Allocate(10, [1, 1, 1]));
        Assert.Equal([0.01m, 0, 0], Money.Allocate(0.01m, [30, 20, 10]));
        Assert.Equal([0m, 0m], Money.Allocate(5, [0, 0]));
    }

    [Fact]
    public void Rateio_nunca_passa_do_valor_de_cada_item()
    {
        var random = new Random(7);
        for (var round = 0; round < 500; round++)
        {
            var weights = Enumerable.Range(0, random.Next(1, 12)).Select(_ => random.Next(0, 5000) / 100m).ToList();
            var total = Money.Round(weights.Sum() * random.Next(0, 101) / 100);
            var parts = Money.Allocate(total, weights);
            Assert.Equal(weights.Sum() == 0 ? 0 : total, parts.Sum());
            Assert.All(parts.Zip(weights), pair => Assert.InRange(pair.First, 0, pair.Second));
        }
    }

    [Fact]
    public void Venda_soma_promocao_desconto_do_item_e_desconto_do_total()
    {
        var totals = SaleCalculator.Calculate(
            [Line(2, 100, Discount.Percent(10), promotional: 80), Line(1, 50)],
            Discount.Amount(4));

        Assert.Equal(250, totals.Subtotal);
        Assert.Equal(40, totals.PromotionDiscount);
        Assert.Equal(16, totals.ItemDiscount);
        Assert.Equal(4, totals.SaleDiscount);
        Assert.Equal(60, totals.TotalDiscount);
        Assert.Equal(190, totals.Total);
        Assert.Equal(totals.Total, totals.Lines.Sum(line => line.Total));
    }

    [Fact]
    public void Quantidade_fracionada_arredonda_por_item()
    {
        var totals = SaleCalculator.Calculate([Line(1.333m, 9.99m), Line(0.5m, 0.01m)], Discount.None);
        Assert.Equal([13.32m, 0.01m], totals.Lines.Select(line => line.Total));
        Assert.Equal(13.33m, totals.Total);
    }

    [Theory]
    [InlineData(DiscountKind.Percent, 10, true)]
    [InlineData(DiscountKind.Percent, 10.5, false)]
    [InlineData(DiscountKind.Amount, 10, true)]
    [InlineData(DiscountKind.Amount, 10.01, false)]
    public void Desconto_do_item_respeita_o_limite(DiscountKind kind, decimal value, bool isAccepted)
    {
        var issues = SaleCalculator.CheckDiscounts([Line(1, 100, new Discount(kind, value))], Discount.None, maxPercent: 10);
        Assert.Equal(isAccepted ? [] : [SaleCalculator.LimitIssue], issues.Select(issue => issue.Code));
    }

    [Fact]
    public void Somar_desconto_no_item_e_no_total_nao_burla_o_limite()
    {
        var lines = new[] { Line(1, 100, Discount.Percent(10)) };
        Assert.Empty(SaleCalculator.CheckDiscounts(lines, Discount.None, maxPercent: 10));
        Assert.Equal(SaleCalculator.LimitIssue, Assert.Single(SaleCalculator.CheckDiscounts(lines, Discount.Percent(1), maxPercent: 10)).Code);
    }

    [Fact]
    public void Preco_promocional_nao_consome_o_limite_de_desconto()
    {
        Assert.Empty(SaleCalculator.CheckDiscounts([Line(1, 100, Discount.Percent(10), promotional: 40)], Discount.None, maxPercent: 10));
    }

    [Fact]
    public void Limite_aceita_o_arredondamento_de_cada_item()
    {
        // 10% de 0,05 são 0,005, que sobe para 0,01 em cada item; a soma fica um pouco acima de 10% do total.
        var lines = Enumerable.Range(0, 5).Select(_ => Line(1, 0.05m, Discount.Percent(10))).ToList();
        Assert.Empty(SaleCalculator.CheckDiscounts(lines, Discount.None, maxPercent: 10));
    }

    [Theory]
    [InlineData(DiscountKind.Amount, -1, "sale.discount.negative")]
    [InlineData(DiscountKind.Percent, 101, "sale.discount.excessive")]
    [InlineData(DiscountKind.Amount, 100.01, "sale.discount.excessive")]
    public void Desconto_impossivel_e_recusado_mesmo_com_limite_de_cem_por_cento(DiscountKind kind, decimal value, string expected)
    {
        var discount = new Discount(kind, value);
        Assert.Contains(SaleCalculator.CheckDiscounts([Line(1, 100, discount)], Discount.None, 100), issue => issue.Code == expected);
        Assert.Contains(SaleCalculator.CheckDiscounts([Line(1, 100)], discount, 100), issue => issue.Code == expected);
    }

    [Fact]
    public void Margem_e_lucro_sobre_o_preco_de_venda()
    {
        Assert.Equal(new Profit(60, 60), Profit.Calculate(40, 100));
        Assert.Equal(new Profit(-10, -20), Profit.Calculate(60, 50));
        Assert.Equal(66.67m, Profit.Calculate(10, 30)!.MarginPercent);
        Assert.Null(Profit.Calculate(null, 100));
        Assert.Null(Profit.Calculate(10, null));
        Assert.Null(Profit.Calculate(10, 0));
    }
}
