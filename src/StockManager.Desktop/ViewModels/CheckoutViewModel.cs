using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using StockManager.Desktop.Services;
using StockManager.Desktop.ViewModels.Dialogs;

namespace StockManager.Desktop.ViewModels;

/// <summary>
/// Caixa da loja. Os produtos entram pelo leitor de código de barras ou pela pesquisa, com a quantidade e, quando é o caso, o preço de
/// atacado; a lista da venda mostra cada item com o subtotal. Finalizar pede a forma de pagamento, mostra o troco e oferece o comprovante.
/// Os preços são sempre os do cadastro e são conferidos de novo ao concluir.
/// </summary>
public sealed partial class CheckoutViewModel : StorePageViewModel
{
    private readonly ICatalogService _catalog;
    private readonly ISaleService _sales;
    private readonly ICashService _cash;
    private readonly ISettingsService _settings;
    private readonly SalesCoordinator _coordinator;
    private readonly TimeProvider _clock;
    private Guid _publicId = Guid.NewGuid();

    public CheckoutViewModel(
        ICatalogService catalog,
        ISaleService sales,
        ICashService cash,
        ISettingsService settings,
        SalesCoordinator coordinator,
        PageServices services,
        TimeProvider clock)
        : base(services)
    {
        _catalog = catalog;
        _sales = sales;
        _cash = cash;
        _settings = settings;
        _coordinator = coordinator;
        _clock = clock;
        Finder = new ProductFinder(catalog, () => Today);
        Finder.PropertyChanged += OnFinderChanged;
        Items.CollectionChanged += OnItemsChanged;
        Recalculate();
    }

    /// <summary>Pede à tela que leve o foco à pesquisa, pronta para o próximo produto.</summary>
    public event EventHandler? SearchFocusRequested;

    /// <summary>Pesquisa dos produtos, pelo nome ou pelo código de barras.</summary>
    public ProductFinder Finder { get; }

    /// <summary>Lista da venda.</summary>
    public ObservableCollection<SaleLineViewModel> Items { get; } = [];

    public bool HasItems => Items.Count > 0;

    /// <summary>Quantidade do próximo produto a entrar.</summary>
    [ObservableProperty]
    public partial decimal? Quantity { get; set; } = 1;

    /// <summary>O próximo produto entra pelo preço de atacado.</summary>
    [ObservableProperty]
    public partial bool IsWholesaleChosen { get; set; }

    /// <summary>Quantidade vezes o preço do produto escolhido na lista, antes de ele entrar na venda.</summary>
    [ObservableProperty]
    public partial string EntryText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveLineCommand))]
    public partial SaleLineViewModel? SelectedLine { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CustomerText), nameof(HasCustomer))]
    [NotifyCanExecuteChangedFor(nameof(ClearCustomerCommand))]
    public partial Customer? Customer { get; private set; }

    public string CustomerText => Customer?.Name ?? Sale.UnidentifiedCustomer;

    public bool HasCustomer => Customer is not null;

    [ObservableProperty]
    public partial decimal Total { get; private set; }

    [ObservableProperty]
    public partial string TotalText { get; private set; } = string.Empty;

    /// <summary>Quantos itens e quantas peças a venda tem.</summary>
    [ObservableProperty]
    public partial string CountText { get; private set; } = string.Empty;

    /// <summary>Quanto o atacado e as promoções tiraram do preço de varejo; vazio quando nada.</summary>
    [ObservableProperty]
    public partial string SavingsText { get; private set; } = string.Empty;

    /// <summary>Última venda concluída neste caixa, para imprimir o comprovante de novo.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LastSaleText))]
    [NotifyCanExecuteChangedFor(nameof(PrintLastReceiptCommand))]
    public partial Sale? LastSale { get; private set; }

    public string LastSaleText => LastSale is { } sale ? $"Última venda: {sale.NumberText}, {BrazilianFormat.Money(sale.Total)}" : string.Empty;

    private bool HasLastSale => LastSale is not null;

    private bool HasSelectedMatch => Finder.Selected is not null;

    private bool HasSelectedLine => SelectedLine is not null;

    private DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    public override async Task ActivateAsync()
    {
        if (_coordinator.TakeRequestedCustomer() is { } customer && customer.Id != Customer?.Id)
        {
            if (HasItems)
            {
                Services.Notifications.ShowInfo($"A venda em andamento passou a ser de {customer.Name}.");
            }

            Customer = customer;
        }

        await base.ActivateAsync();
        SearchFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    public override bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if (modifiers == ModifierKeys.None && key == Key.F2)
        {
            return Run(FinishCommand);
        }

        if (modifiers == ModifierKeys.None && key == Key.F3)
        {
            return Run(ChooseCustomerCommand);
        }

        if (modifiers == ModifierKeys.Control && key == Key.F)
        {
            SearchFocusRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        return base.HandleShortcut(key, modifiers);
    }

    /// <summary>Quem estava usando saiu: a venda em andamento não passa para a próxima pessoa.</summary>
    public override void Abandon()
    {
        Clear();
        LastSale = null;
    }

    /// <summary>
    /// Procura pelo texto digitado e acrescenta o produto quando ele é um só, como acontece com o leitor de código de barras. Com vários
    /// encontrados, a lista recebe o foco para a escolha.
    /// </summary>
    /// <returns>Verdadeiro quando um produto entrou na venda.</returns>
    public async Task<bool> AddTypedAsync() => await Finder.FindTypedAsync() is { } product && Add(product);

    /// <summary>Aviso de que a loja só vende com o caixa aberto e ele está fechado.</summary>
    [ObservableProperty]
    public partial bool IsCashClosed { get; private set; }

    protected override async Task LoadAsync()
    {
        IsCashClosed = _settings.Current.Store.RequiresOpenCashRegister && !(await _cash.GetStateAsync()).IsOpen;
        await Finder.RefreshAsync();
    }

    [RelayCommand]
    private void OpenCash() => Services.Navigation.GoTo(StorePage.Cash);

    private bool Add(Product product)
    {
        if (!product.IsAvailable)
        {
            Finder.Message = $"\"{product.FullName}\" está desativado e não pode ser vendido.";
            return false;
        }

        if (product.Price is null)
        {
            Finder.Message = $"\"{product.FullName}\" está sem preço de venda. Informe-o em Produtos.";
            return false;
        }

        var quantity = Quantity is > 0 and { } typed ? typed : 1;
        var hasWholesale = product.Family?.WholesalePrice is not null;
        var wholesale = IsWholesaleChosen && hasWholesale;
        var line = Items.FirstOrDefault(item => item.Product.Id == product.Id && item.IsWholesaleChosen == wholesale);
        if (line is null)
        {
            line = new SaleLineViewModel(product, Today, quantity, wholesale);
            Items.Add(line);
        }
        else
        {
            line.Quantity = (line.Quantity ?? 0) + quantity;
        }

        SelectedLine = line;
        var notice = IsWholesaleChosen && !hasWholesale
            ? $"\"{product.FullName}\" não tem preço de atacado: entrou pelo preço de varejo."
            : string.Empty;
        Quantity = 1;
        IsWholesaleChosen = false;
        Finder.Reset(notice);
        return true;
    }

    /// <summary>Um preço mudou no cadastro enquanto a venda era montada: os itens passam a mostrar os valores de agora.</summary>
    private async Task RefreshPricesAsync()
    {
        foreach (var line in Items.ToList())
        {
            var family = await _catalog.FindAsync(line.Product.FamilyId);
            if (family?.Variations.Find(variation => variation.Id == line.Product.Id) is { } current)
            {
                current.Family ??= family;
                line.Replace(current);
            }
        }

        Recalculate();
    }

    private void Recalculate()
    {
        var totals = SaleCalculator.Calculate([.. Items.Select(item => item.ToLine())], Discount.None);
        var allowsNegativeStock = _settings.Current.Store.AllowsNegativeStock;
        for (var index = 0; index < Items.Count; index++)
        {
            Items[index].Show(totals.Lines[index], allowsNegativeStock);
        }

        Total = totals.Total;
        TotalText = BrazilianFormat.Money(totals.Total);
        SavingsText = totals.PromotionDiscount > 0 ? $"Atacado e promoções: −{BrazilianFormat.Money(totals.PromotionDiscount)}" : string.Empty;
        var pieces = Items.Sum(item => item.Quantity ?? 0);
        CountText = Items.Count switch
        {
            0 => "Nenhum produto",
            1 => $"1 produto · {BrazilianFormat.Quantity(pieces)} {(pieces == 1 ? "unidade" : "unidades")}",
            _ => $"{Items.Count} produtos · {BrazilianFormat.Quantity(pieces)} unidades",
        };
        UpdateEntry();
    }

    private void UpdateEntry()
    {
        if (Finder.Selected is not { } match)
        {
            EntryText = string.Empty;
            return;
        }

        var quantity = Quantity is > 0 and { } typed ? typed : 1;
        var price = match.Product.Family?.GetSalePrice(match.Product, Today, quantity, IsWholesaleChosen) ?? match.Product.Price ?? 0;
        EntryText = $"{BrazilianFormat.Quantity(quantity)} × {BrazilianFormat.Money(price)} = {BrazilianFormat.Money(Money.Round(price * quantity))}";
    }

    private void Clear()
    {
        Items.Clear();
        Customer = null;
        _publicId = Guid.NewGuid();
        Quantity = 1;
        IsWholesaleChosen = false;
        Finder.Reset();
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var line in e.NewItems?.OfType<SaleLineViewModel>() ?? [])
        {
            line.PropertyChanged += OnLineChanged;
        }

        foreach (var line in e.OldItems?.OfType<SaleLineViewModel>() ?? [])
        {
            line.PropertyChanged -= OnLineChanged;
        }

        OnPropertyChanged(nameof(HasItems));
        FinishCommand.NotifyCanExecuteChanged();
        ClearSaleCommand.NotifyCanExecuteChanged();
        Recalculate();
    }

    private void OnLineChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SaleLineViewModel.Quantity) or nameof(SaleLineViewModel.IsWholesaleChosen) or nameof(SaleLineViewModel.Product))
        {
            Recalculate();
        }
    }

    private void OnFinderChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ProductFinder.Selected))
        {
            AddSelectedCommand.NotifyCanExecuteChanged();
            UpdateEntry();
        }
    }

    partial void OnQuantityChanged(decimal? value) => UpdateEntry();

    partial void OnIsWholesaleChosenChanged(bool value) => UpdateEntry();

    /// <summary>Acrescenta o produto digitado ou, sem texto, o escolhido na lista.</summary>
    [RelayCommand]
    private async Task AddTypedProductAsync()
    {
        if (await AddTypedAsync())
        {
            SearchFocusRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedMatch))]
    private void AddSelected()
    {
        if (Finder.Selected is { } match && Add(match.Product))
        {
            SearchFocusRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    [RelayCommand]
    private void AddMatch(ProductMatch match)
    {
        ArgumentNullException.ThrowIfNull(match);
        if (Add(match.Product))
        {
            SearchFocusRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedLine))]
    private void RemoveLine(SaleLineViewModel? line)
    {
        if ((line ?? SelectedLine) is { } removed)
        {
            var index = Items.IndexOf(removed);
            Items.Remove(removed);
            SelectedLine = Items.Count == 0 ? null : Items[Math.Min(index, Items.Count - 1)];
        }
    }

    [RelayCommand(CanExecute = nameof(HasItems))]
    private async Task ClearSaleAsync()
    {
        if (await Services.Dialogs.ConfirmAsync(
            "Limpar a venda em andamento?", "Os produtos e o cliente escolhidos saem da lista. Nada foi gravado ainda.", "Limpar", isDestructive: true))
        {
            Clear();
            SearchFocusRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    [RelayCommand]
    private async Task ChooseCustomerAsync()
    {
        if (await _coordinator.PickCustomerAsync() is { } customer)
        {
            Customer = customer;
        }
    }

    [RelayCommand(CanExecute = nameof(HasCustomer))]
    private void ClearCustomer() => Customer = null;

    [RelayCommand(CanExecute = nameof(HasItems))]
    private async Task FinishAsync()
    {
        var store = _settings.Current.Store;
        await Services.Guard.RunAsync(AccessRight.RegisterSales, "registrar vendas", async () =>
        {
            var dialog = new FinishSaleDialogViewModel(
                new FinishSaleData([.. Items], Customer, store, _publicId),
                new FinishSaleServices(_sales, Services.Guard, Services.Access, RefreshPricesAsync, _coordinator.PickCustomerAsync, _clock),
                Services.Dialogs);
            var sale = await Services.Dialogs.ShowAsync(dialog);

            // O cliente escolhido na finalização, como para o carnê, continua na venda se o operador voltar a ela.
            Customer = dialog.Customer;
            if (sale is null)
            {
                return;
            }

            Clear();
            LastSale = sale;
            await _coordinator.ShowSaleDoneAsync(sale, dialog.Change);
        });
        SearchFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand(CanExecute = nameof(HasLastSale))]
    private async Task PrintLastReceiptAsync() => await _coordinator.PrintReceiptAsync(LastSale!.Id);
}
