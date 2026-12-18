using CommunityToolkit.Mvvm.ComponentModel;
using LabelStudio.Application.DTOs;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>
/// Item da venda em andamento. O preço é sempre o do cadastro: o de varejo, o promocional dentro da validade ou o de atacado, quando o
/// operador marca "Atacado" ou a quantidade chega à mínima do produto.
/// </summary>
public sealed partial class SaleLineViewModel : ObservableObject
{
    private readonly DateOnly _today;

    public SaleLineViewModel(Product product, DateOnly today, decimal quantity = 1, bool isWholesaleChosen = false)
    {
        ArgumentNullException.ThrowIfNull(product);
        _today = today;
        Product = product;
        Quantity = quantity;
        IsWholesaleChosen = isWholesaleChosen && product.Family?.WholesalePrice is not null;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Description), nameof(Code), nameof(UnitPrice), nameof(PriceText), nameof(PriceNote), nameof(IsWholesale), nameof(HasWholesale),
        nameof(StockText), nameof(QuantityDecimals))]
    public partial Product Product { get; private set; }

    public string Description => Product.FullName;

    public string Code => Product.Barcode.Length > 0 ? Product.Barcode : Product.Code;

    /// <summary>Preço de varejo do cadastro.</summary>
    public decimal ListPrice => Product.Price ?? 0;

    /// <summary>Preço que vale para esta quantidade: o de atacado, o promocional ou o de varejo, o que for menor entre os que se aplicam.</summary>
    public decimal UnitPrice => Product.Family?.GetSalePrice(Product, _today, Quantity ?? 0, IsWholesaleChosen) ?? ListPrice;

    /// <summary>O produto tem preço de atacado: a lista oferece a opção.</summary>
    public bool HasWholesale => Product.Family?.WholesalePrice is not null;

    /// <summary>O preço cobrado é o de atacado.</summary>
    public bool IsWholesale =>
        Product.Family is { } family && family.AppliesWholesale(Quantity ?? 0, IsWholesaleChosen) && UnitPrice == family.WholesalePrice;

    public string PriceText => BrazilianFormat.Money(UnitPrice);

    /// <summary>Por que o preço é diferente do de varejo.</summary>
    public string PriceNote => IsWholesale
        ? "Atacado"
        : UnitPrice < ListPrice ? $"Promoção, de {BrazilianFormat.Money(ListPrice)}" : string.Empty;

    public int QuantityDecimals => (Product.Family?.Unit ?? MeasureUnit.Unit).AllowsFractions() ? 3 : 0;

    public string StockText => $"{BrazilianFormat.Quantity(Product.Stock)} em estoque";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnitPrice), nameof(PriceText), nameof(PriceNote), nameof(IsWholesale))]
    public partial decimal? Quantity { get; set; }

    /// <summary>O operador marcou "Atacado" para este item.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UnitPrice), nameof(PriceText), nameof(PriceNote), nameof(IsWholesale))]
    public partial bool IsWholesaleChosen { get; set; }

    /// <summary>Quantidade vezes o preço.</summary>
    [ObservableProperty]
    public partial string TotalText { get; private set; } = string.Empty;

    /// <summary>A quantidade passa do saldo e a loja não vende sem estoque.</summary>
    [ObservableProperty]
    public partial bool IsShort { get; private set; }

    public SaleLine ToLine() => new(Quantity ?? 0, ListPrice, UnitPrice, Discount.None);

    public SaleDraftItem ToDraft() => new(Product.Id, Quantity ?? 0, Discount.None, IsWholesaleChosen);

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => Description;

    internal void Show(SaleLineTotals totals, bool allowsNegativeStock)
    {
        TotalText = BrazilianFormat.Money(totals.Gross - totals.PromotionDiscount - totals.Discount);
        IsShort = !allowsNegativeStock && (Quantity ?? 0) > Product.Stock;
    }

    internal void Replace(Product product) => Product = product;
}
