using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;

namespace LabelStudio.Desktop.ViewModels.Dialogs;

/// <summary>Cadastro ou alteração de um produto.</summary>
public sealed partial class ProductDialogViewModel : DialogViewModel<Product>
{
    private readonly Product _product;
    private readonly IProductService _products;

    public ProductDialogViewModel(Product product, IProductService products)
    {
        _product = product.Clone();
        _products = products;
        Name = product.Name;
        Code = product.Code;
        Price = product.Price is { } price ? ElementTextResolver.FormatPrice(price) : string.Empty;
        Size = product.Size;
        Color = product.Color;
        Barcode = product.Barcode;
        Brand = product.Brand;
    }

    public override string Title => _product.Id == 0 ? "Novo produto" : "Editar produto";

    public override double Width => 560;

    public override ICommand AcceptCommand => SaveCommand;

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial string Code { get; set; }

    [ObservableProperty]
    public partial string Price { get; set; }

    [ObservableProperty]
    public partial string Size { get; set; }

    [ObservableProperty]
    public partial string Color { get; set; }

    [ObservableProperty]
    public partial string Barcode { get; set; }

    [ObservableProperty]
    public partial string Brand { get; set; }

    [ObservableProperty]
    public partial string Error { get; private set; } = string.Empty;

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (!ElementTextResolver.TryParsePrice(Price, out var price))
        {
            Error = "Digite o preço em números, como 59,90.";
            return;
        }

        _product.Name = Name;
        _product.Code = Code;
        _product.Price = price;
        _product.Size = Size;
        _product.Color = Color;
        _product.Barcode = Barcode;
        _product.Family ??= new ProductFamily();
        _product.Family.Brand = Brand;
        var result = await _products.SaveAsync(_product);
        Error = result.ErrorMessage;
        if (result.Succeeded)
        {
            Close(result.Value);
        }
    }
}
