using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace LabelStudio.Domain.ValueObjects;

/// <summary>Desconto como foi digitado: em dinheiro ou em percentual.</summary>
public sealed record Discount(DiscountKind Kind, decimal Value)
{
    public static Discount None { get; } = new(DiscountKind.Amount, 0);

    public static Discount Percent(decimal value) => new(DiscountKind.Percent, value);

    public static Discount Amount(decimal value) => new(DiscountKind.Amount, value);

    /// <summary>Valor em dinheiro sobre uma base, sem passar dela.</summary>
    public decimal GetAmount(decimal basis) =>
        Math.Clamp(Money.Round(Kind == DiscountKind.Percent ? basis * Value / 100 : Value), 0, Math.Max(0, basis));
}

/// <param name="Quantity">Quantidade vendida.</param>
/// <param name="ListPrice">Preço de venda do cadastro.</param>
/// <param name="UnitPrice">Preço aplicado: o promocional, quando vale, ou o de venda.</param>
/// <param name="Discount">Desconto do operador neste item.</param>
public sealed record SaleLine(decimal Quantity, decimal ListPrice, decimal UnitPrice, Discount Discount)
{
    /// <summary>Valor antes de promoção e descontos.</summary>
    public decimal Gross => Money.Round(ListPrice * Quantity);

    /// <summary>Valor a cobrar se o operador não desse desconto.</summary>
    public decimal Charged => Money.Round(UnitPrice * Quantity);
}

/// <summary>Contas de um item. <see cref="Total"/> é exatamente o valor bruto menos os três descontos.</summary>
public sealed record SaleLineTotals(decimal Gross, decimal PromotionDiscount, decimal Discount, decimal SaleDiscountShare)
{
    public decimal Total => Gross - PromotionDiscount - Discount - SaleDiscountShare;
}

/// <summary>Contas de uma venda.</summary>
public sealed record SaleTotals(IReadOnlyList<SaleLineTotals> Lines)
{
    public decimal Subtotal => Lines.Sum(line => line.Gross);

    public decimal PromotionDiscount => Lines.Sum(line => line.PromotionDiscount);

    public decimal ItemDiscount => Lines.Sum(line => line.Discount);

    public decimal SaleDiscount => Lines.Sum(line => line.SaleDiscountShare);

    public decimal TotalDiscount => PromotionDiscount + ItemDiscount + SaleDiscount;

    public decimal Total => Lines.Sum(line => line.Total);
}
