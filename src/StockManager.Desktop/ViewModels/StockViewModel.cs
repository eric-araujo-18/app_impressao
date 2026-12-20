using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.Controls;
using StockManager.Desktop.Services;
using StockManager.Desktop.ViewModels.Dialogs;

namespace StockManager.Desktop.ViewModels;

/// <summary>Saldo de uma variação.</summary>
public sealed record StockRow(Product Product)
{
    public string Name => Product.FullName;

    public string Code => Product.Code;

    public string Category => Product.Family?.Category?.FullName ?? string.Empty;

    public string Location => Product.Family?.Location ?? string.Empty;

    public string Stock => $"{BrazilianFormat.Quantity(Product.Stock)} {Product.Family?.Unit.ToAbbreviation()}";

    public string Minimum => Product.MinimumStock > 0 ? BrazilianFormat.Quantity(Product.MinimumStock) : string.Empty;

    public string Status => ProductFamily.GetStockLevel(Product.Stock, Product.MinimumStock).ToDisplayName();

    public BadgeTone Tone => ProductFamily.GetStockLevel(Product.Stock, Product.MinimumStock) switch
    {
        StockLevel.Out => BadgeTone.Danger,
        StockLevel.Low => BadgeTone.Warning,
        _ => BadgeTone.Success,
    };

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => Name;
}

/// <summary>Posição do estoque, uma linha por variação, e os lançamentos manuais.</summary>
public sealed partial class StockViewModel : ListPageViewModel<StockRow>
{
    private readonly ICatalogService _catalog;
    private readonly ICategoryService _categories;
    private readonly ISettingsService _settings;
    private readonly CatalogCoordinator _coordinator;
    private readonly MovementsViewModel _movements;
    private readonly SheetExporter _sheets;

    public StockViewModel(
        ICatalogService catalog,
        ICategoryService categories,
        ISettingsService settings,
        CatalogCoordinator coordinator,
        MovementsViewModel movements,
        SheetExporter sheets,
        PageServices services)
        : base(services, new ListNoun("item", "itens"))
    {
        _sheets = sheets;
        _catalog = catalog;
        _categories = categories;
        _settings = settings;
        _coordinator = coordinator;
        _movements = movements;
        Category = CategoryOption.All;
        Level = ProductsViewModel.Levels[0];
    }

    /// <inheritdoc cref="ProductsViewModel.UsesCategories"/>
    [ObservableProperty]
    public partial bool UsesCategories { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<CategoryOption> Categories { get; private set; } = [CategoryOption.All];

    [ObservableProperty]
    public partial CategoryOption Category { get; set; }

    [ObservableProperty]
    public partial Choice<StockLevel?> Level { get; set; }

    protected override bool HasFilters => Category != CategoryOption.All || Level != ProductsViewModel.Levels[0];

    protected override IReadOnlyList<IRelayCommand> SelectionCommands =>
        [EnterStockCommand, RemoveStockCommand, AdjustStockCommand, ShowMovementsCommand, PrintLabelsCommand, EditCommand];

    /// <summary>Mostra os itens em uma situação, como "sem estoque".</summary>
    public void ShowLevel(StockLevel level)
    {
        ChangeFilters(() =>
        {
            SearchText = string.Empty;
            Category = CategoryOption.All;
            Level = ProductsViewModel.Levels.Single(option => option.Value == level);
        });
        Services.Navigation.GoTo(StorePage.Stock);
    }

    protected override object GetKey(StockRow item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Product.Id;
    }

    protected override async Task<PagedResult<StockRow>> FetchAsync(PageRequest page)
    {
        UsesCategories = _settings.Current.Store.UsesCategories;
        Categories = UsesCategories ? await CategoryOption.GetFilterAsync(_categories, Categories) : [CategoryOption.All];
        Category = CategoryOption.Find(Categories, Category);
        var found = await _catalog.SearchVariationsAsync(CreateFilter(), page);
        return new PagedResult<StockRow>([.. found.Items.Select(product => new StockRow(product))], found.TotalCount);
    }

    private CatalogFilter CreateFilter() => new()
    {
        Text = SearchText,
        CategoryId = Category?.Id,
        WithoutCategory = Category?.WithoutCategory == true,
        Level = Level?.Value,
        IsActive = true,
    };

    /// <summary>Grava a posição do estoque em planilha, com a pesquisa e os filtros da tela.</summary>
    [RelayCommand]
    private async Task ExportAsync() => await _sheets.ExportAsync(new ExportRequest(ExportKind.Stock) { Catalog = CreateFilter() });

    protected override void ResetFilters()
    {
        Category = CategoryOption.All;
        Level = ProductsViewModel.Levels[0];
    }

    partial void OnCategoryChanged(CategoryOption value) => ApplyFilters();

    partial void OnLevelChanged(Choice<StockLevel?> value) => ApplyFilters();

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private Task EnterStockAsync() => _coordinator.MoveStockAsync(StockAction.Entry, [Selected!.Product]);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private Task RemoveStockAsync() => _coordinator.MoveStockAsync(StockAction.Exit, [Selected!.Product]);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private Task AdjustStockAsync() => _coordinator.MoveStockAsync(StockAction.Adjustment, [Selected!.Product]);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private void ShowMovements() => _movements.ShowProduct(Selected!.Product);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private async Task EditAsync() => await _coordinator.EditAsync(Selected!.Product.FamilyId);

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void PrintLabels() => _coordinator.PrintLabels([.. Selection.Select(row => row.Product)]);

    [RelayCommand]
    private void GoToProducts() => Services.Navigation.GoTo(StorePage.Products);
}
