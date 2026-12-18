using CommunityToolkit.Mvvm.ComponentModel;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Uma variação na tela do produto. Preço, custo e mínimo em branco acompanham os do produto.</summary>
public sealed partial class VariationRowViewModel : ObservableObject
{
    private readonly Product _source;

    public VariationRowViewModel(Product source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source.Clone();
        Size = source.Size;
        Color = source.Color;
        Code = source.Code;
        Barcode = source.Barcode;
        IsActive = source.IsActive;
        Price = source.HasOwnPrice ? source.Price : null;
        PromotionalPrice = source.HasOwnPrice ? source.PromotionalPrice : null;
        Cost = source.HasOwnCost ? source.Cost : null;
        MinimumStock = source.HasOwnMinimumStock ? source.MinimumStock : null;
    }

    public Guid PublicId => _source.PublicId;

    /// <summary>Variações novas recebem um saldo inicial; nas demais, ele só muda por movimentação.</summary>
    public bool IsNew => _source.Id == 0;

    /// <summary>Saldo das variações já gravadas.</summary>
    public string StockText => BrazilianFormat.Quantity(_source.Stock);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Name))]
    public partial string Size { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Name))]
    public partial string Color { get; set; }

    [ObservableProperty]
    public partial string Code { get; set; }

    [ObservableProperty]
    public partial string Barcode { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOwnPrice))]
    public partial decimal? Price { get; set; }

    [ObservableProperty]
    public partial decimal? PromotionalPrice { get; set; }

    [ObservableProperty]
    public partial decimal? Cost { get; set; }

    [ObservableProperty]
    public partial decimal? MinimumStock { get; set; }

    [ObservableProperty]
    public partial decimal? OpeningStock { get; set; }

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    // Valores do produto, mostrados nos campos em branco.

    [ObservableProperty]
    public partial string FamilyPrice { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string FamilyPromotionalPrice { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string FamilyCost { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string FamilyMinimumStock { get; private set; } = string.Empty;

    /// <summary>Casas decimais das quantidades, conforme a unidade de medida.</summary>
    [ObservableProperty]
    public partial int QuantityDecimals { get; private set; }

    public bool HasOwnPrice => Price is not null;

    /// <summary>Nome usado pelos leitores de tela em cada campo da linha.</summary>
    public string Name
    {
        get
        {
            var name = string.Join(" · ", new[] { Size.Trim(), Color.Trim() }.Where(part => part.Length > 0));
            return name.Length > 0 ? name : "variação sem nome";
        }
    }

    public void ShowFamilyValues(ProductFamily family)
    {
        ArgumentNullException.ThrowIfNull(family);
        FamilyPrice = Format(family.Price);
        FamilyPromotionalPrice = Format(family.PromotionalPrice);
        FamilyCost = Format(family.Cost);
        FamilyMinimumStock = family.MinimumStock > 0 ? BrazilianFormat.Quantity(family.MinimumStock) : string.Empty;
        QuantityDecimals = family.Unit.AllowsFractions() ? 3 : 0;
    }

    public Product ToProduct()
    {
        var product = _source.Clone();
        product.Family = null;
        product.Size = Size;
        product.Color = Color;
        product.Code = Code;
        product.Barcode = Barcode;
        product.IsActive = IsActive;
        product.HasOwnPrice = HasOwnPrice;
        product.Price = Price;
        product.PromotionalPrice = HasOwnPrice ? PromotionalPrice : null;
        product.HasOwnCost = Cost is not null;
        product.Cost = Cost;
        product.HasOwnMinimumStock = MinimumStock is not null;
        product.MinimumStock = MinimumStock ?? 0;
        return product;
    }

    public override string ToString() => Name;

    private static string Format(decimal? value) => value?.ToString("N2", MeasurementText.Culture) ?? string.Empty;
}
