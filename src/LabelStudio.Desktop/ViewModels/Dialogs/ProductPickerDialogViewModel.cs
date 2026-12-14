using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.ViewModels.Dialogs;

/// <summary>Produtos escolhidos, já repetidos conforme a quantidade de cada um.</summary>
public sealed record ProductSelection(IReadOnlyList<LabelContent> Contents, bool Append);

/// <summary>Produto na lista de escolha, com a quantidade de etiquetas.</summary>
public sealed partial class ProductChoice(Product product, Action changed) : ObservableObject
{
    public Product Product => product;

    public string Details => string.Join(" · ", new[]
    {
        product.Code,
        product.Size,
        product.Color,
        product.Price is { } price ? $"R$ {ElementTextResolver.FormatPrice(price)}" : string.Empty,
    }.Where(part => part.Length > 0));

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial double? Quantity { get; set; } = 1;

    partial void OnIsSelectedChanged(bool value) => changed();

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"{product.Name}. {Details}";

    partial void OnQuantityChanged(double? value)
    {
        // Informar uma quantidade já indica que o produto é desejado.
        if (value > 1)
        {
            IsSelected = true;
        }

        changed();
    }
}

/// <summary>Escolha de um ou mais produtos cadastrados para preencher as etiquetas.</summary>
public sealed partial class ProductPickerDialogViewModel : DialogViewModel<ProductSelection>
{
    private readonly IProductService _products;
    private readonly Dictionary<int, ProductChoice> _known = [];

    public ProductPickerDialogViewModel(IProductService products, bool canAppend)
    {
        _products = products;
        CanAppend = canAppend;
        Append = canAppend;
        _ = SearchAsync();
    }

    public override string Title => "Escolher produtos";

    public override double Width => 680;

    public override ICommand AcceptCommand => ConfirmCommand;

    public override bool IsTall => true;

    public ObservableCollection<ProductChoice> Items { get; } = [];

    /// <summary>Permite acrescentar à lista em vez de substituí-la.</summary>
    public bool CanAppend { get; }

    [ObservableProperty]
    public partial bool Append { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsCatalogEmpty { get; private set; }

    [ObservableProperty]
    public partial bool HasNoMatches { get; private set; }

    public int TotalLabels => Selected.Sum(choice => (int)(choice.Quantity ?? 1));

    public string ConfirmText => TotalLabels switch
    {
        0 => "Usar produtos",
        1 => "Usar 1 etiqueta",
        var total => $"Usar {total} etiquetas",
    };

    public bool IsOverLimit => TotalLabels > LabelDocumentValidator.MaxContents;

    public static string LimitMessage => $"O limite é de {LabelDocumentValidator.MaxContents} etiquetas diferentes por impressão.";

    private IEnumerable<ProductChoice> Selected => _known.Values.Where(choice => choice.IsSelected);

    partial void OnSearchTextChanged(string value) => _ = SearchAsync();

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private void Confirm() => Close(new ProductSelection(
        [.. Selected.SelectMany(choice => Enumerable.Repeat(LabelContent.FromProduct(choice.Product), (int)(choice.Quantity ?? 1)))],
        CanAppend && Append));

    private bool CanConfirm() => TotalLabels > 0 && !IsOverLimit;

    [RelayCommand]
    private void SelectAll()
    {
        var select = Items.Any(item => !item.IsSelected);
        foreach (var item in Items)
        {
            item.IsSelected = select;
        }
    }

    private async Task SearchAsync()
    {
        var text = SearchText;
        var found = await _products.SearchAsync(text);
        if (text != SearchText)
        {
            return;
        }

        // As escolhas já feitas continuam valendo quando a pesquisa muda.
        Items.Clear();
        foreach (var product in found)
        {
            if (!_known.TryGetValue(product.Id, out var choice))
            {
                choice = new ProductChoice(product, OnSelectionChanged);
                _known.Add(product.Id, choice);
            }

            Items.Add(choice);
        }

        IsCatalogEmpty = found.Count == 0 && text.Length == 0;
        HasNoMatches = found.Count == 0 && text.Length > 0;
    }

    private void OnSelectionChanged()
    {
        OnPropertyChanged(nameof(TotalLabels));
        OnPropertyChanged(nameof(ConfirmText));
        OnPropertyChanged(nameof(IsOverLimit));
        ConfirmCommand.NotifyCanExecuteChanged();
    }
}
