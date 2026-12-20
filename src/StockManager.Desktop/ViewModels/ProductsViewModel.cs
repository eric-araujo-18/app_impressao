using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using StockManager.Desktop.Services;
using StockManager.Desktop.ViewModels.Dialogs;

namespace StockManager.Desktop.ViewModels;

/// <summary>
/// Cadastro de produtos, como na planilha da loja: a pesquisa e a lista no alto e, embaixo, o formulário do produto marcado, com Novo,
/// Cadastrar, Alterar e Excluir.
/// </summary>
public sealed partial class ProductsViewModel : ListPageViewModel<ProductRow>
{
    private static readonly Choice<string?> AllBrands = new(null, "Todas as marcas");
    private static readonly Choice<string?> AllSuppliers = new(null, "Todos os fornecedores");

    private readonly ICatalogService _catalog;
    private readonly ICategoryService _categories;
    private readonly ISettingsService _settings;
    private readonly CatalogCoordinator _coordinator;
    private readonly MovementsViewModel _movements;
    private readonly TimeProvider _clock;
    private readonly SheetExporter _sheets;

    public ProductsViewModel(
        ICatalogService catalog,
        ICategoryService categories,
        IStockService stock,
        ISettingsService settings,
        CatalogCoordinator coordinator,
        MovementsViewModel movements,
        SheetExporter sheets,
        PageServices services,
        TimeProvider clock)
        : base(services, new ListNoun("produto", "produtos"))
    {
        _sheets = sheets;
        _catalog = catalog;
        _categories = categories;
        _settings = settings;
        _coordinator = coordinator;
        _movements = movements;
        _clock = clock;

        // Antes dos filtros: mudar um filtro já relê a lista, e a leitura preenche o formulário.
        Form = new ProductFormViewModel(catalog, stock, settings, coordinator, services);
        Form.Cleared += (_, _) => ClearSelection();
        Category = CategoryOption.All;
        Status = Statuses[0];
        Level = Levels[0];
    }

    /// <summary>Formulário do produto marcado na lista, ou de um novo.</summary>
    public ProductFormViewModel Form { get; }

    [ObservableProperty]
    public partial IReadOnlyList<Choice<string?>> Brands { get; private set; } = [AllBrands];

    [ObservableProperty]
    public partial Choice<string?> Brand { get; set; } = AllBrands;

    [ObservableProperty]
    public partial IReadOnlyList<Choice<string?>> Suppliers { get; private set; } = [AllSuppliers];

    [ObservableProperty]
    public partial Choice<string?> Supplier { get; set; } = AllSuppliers;

    public static IReadOnlyList<Choice<bool?>> Statuses { get; } =
        [new(true, "Ativos"), new(false, "Desativados"), new(null, "Ativos e desativados")];

    public static IReadOnlyList<Choice<StockLevel?>> Levels { get; } =
    [
        new(null, "Qualquer estoque"),
        new(StockLevel.Normal, "Com estoque"),
        new(StockLevel.Low, StockLevel.Low.ToDisplayName()),
        new(StockLevel.Out, StockLevel.Out.ToDisplayName()),
    ];

    /// <summary>A loja organiza os produtos em categorias; desligado, o filtro e a coluna somem.</summary>
    [ObservableProperty]
    public partial bool UsesCategories { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<CategoryOption> Categories { get; private set; } = [CategoryOption.All];

    [ObservableProperty]
    public partial CategoryOption Category { get; set; }

    [ObservableProperty]
    public partial Choice<bool?> Status { get; set; }

    [ObservableProperty]
    public partial Choice<StockLevel?> Level { get; set; }

    /// <summary>Mostra só o que tem código em branco ou repetido.</summary>
    [ObservableProperty]
    public partial bool OnlyMissingCodes { get; set; }

    /// <summary>Aviso sobre códigos em branco ou repetidos, vindos de antes de eles serem exclusivos.</summary>
    [ObservableProperty]
    public partial string MissingCodesText { get; private set; } = string.Empty;

    public string ToggleActiveText => Selection.Count > 0 && Selection.All(row => !row.Family.IsActive) ? "Ativar" : "Desativar";

    protected override bool HasFilters =>
        Category != CategoryOption.All || Status != Statuses[0] || Level != Levels[0] || OnlyMissingCodes || Brand.Value is not null
        || Supplier.Value is not null;

    /// <summary>A coluna e o campo do preço de compra dependem de quem está usando.</summary>
    protected override bool ReloadsForEachUser => true;

    protected override IReadOnlyList<IRelayCommand> SelectionCommands =>
    [
        EditCommand, DuplicateCommand, ToggleActiveCommand, DeleteCommand, PrintLabelsCommand,
        EnterStockCommand, RemoveStockCommand, AdjustStockCommand, ShowMovementsCommand,
    ];

    /// <summary>Mostra os produtos de uma categoria.</summary>
    public void ShowCategory(CategoryOption category) => Show(() => Category = category);

    /// <summary>Mostra os produtos em uma situação de estoque.</summary>
    public void ShowLevel(StockLevel level) => Show(() => Level = Levels.Single(option => option.Value == level));

    public override bool HandleShortcut(Key key, ModifierKeys modifiers) =>
        key == Key.N && modifiers == ModifierKeys.Control ? Run(Form.NewCommand) : base.HandleShortcut(key, modifiers);

    /// <summary>Quem estava usando saiu: o formulário não passa para a próxima pessoa.</summary>
    public override void Abandon()
    {
        Form.Abandon();
        base.Abandon();
    }

    protected override object GetKey(ProductRow item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Family.Id;
    }

    protected override async Task<PagedResult<ProductRow>> FetchAsync(PageRequest page)
    {
        UsesCategories = _settings.Current.Store.UsesCategories;
        Categories = UsesCategories ? await CategoryOption.GetFilterAsync(_categories, Categories) : [CategoryOption.All];
        Category = CategoryOption.Find(Categories, Category);
        var suggestions = await _catalog.GetSuggestionsAsync();
        Form.Suggestions = suggestions;
        Brands = [AllBrands, .. suggestions.Brands.Select(brand => new Choice<string?>(brand, brand))];
        Brand = Brands.FirstOrDefault(choice => choice == Brand) ?? AllBrands;
        Suppliers = [AllSuppliers, .. suggestions.Suppliers.Select(supplier => new Choice<string?>(supplier, supplier))];
        Supplier = Suppliers.FirstOrDefault(choice => choice == Supplier) ?? AllSuppliers;
        Form.Refresh();
        var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
        var found = await _catalog.SearchAsync(CreateFilter(), page);
        return new PagedResult<ProductRow>([.. found.Items.Select(family => new ProductRow(family, today))], found.TotalCount);
    }

    protected override async Task<bool> HasHiddenItemsAsync() =>
        (await _catalog.SearchAsync(new CatalogFilter(), new PageRequest(0, 1))).TotalCount > 0;

    protected override async Task OnLoadedAsync()
    {
        var count = await _catalog.CountMissingCodesAsync();
        MissingCodesText = count switch
        {
            0 => string.Empty,
            1 => "1 item está sem código, sem código de barras ou com um código repetido.",
            _ => $"{count:N0} itens estão sem código, sem código de barras ou com um código repetido.",
        };
        if (count == 0 && OnlyMissingCodes)
        {
            OnlyMissingCodes = false;
        }

        if (Selected is null)
        {
            // O produto do formulário saiu da lista: pode ter sido excluído ou desativado.
            await Form.ReloadAsync();
        }
    }

    protected override void OnSelectionUpdated()
    {
        OnPropertyChanged(nameof(ToggleActiveText));
        if (Selected is { } row)
        {
            Form.Show(row.Family);
        }
    }

    protected override void ResetFilters()
    {
        Category = CategoryOption.All;
        Status = Statuses[0];
        Level = Levels[0];
        OnlyMissingCodes = false;
        Brand = AllBrands;
        Supplier = AllSuppliers;
    }

    /// <summary>Grava os produtos da lista em planilha, uma linha por variação, com a pesquisa e os filtros da tela.</summary>
    [RelayCommand]
    private async Task ExportAsync() => await _sheets.ExportAsync(new ExportRequest(ExportKind.Products) { Catalog = CreateFilter() });

    private CatalogFilter CreateFilter() => new()
    {
        Text = SearchText,
        Brand = Brand.Value,
        Supplier = Supplier.Value,
        CategoryId = Category?.Id,
        WithoutCategory = Category?.WithoutCategory == true,
        IsActive = Status?.Value,
        Level = Level?.Value,
        NeedsCodes = OnlyMissingCodes,
    };

    private void Show(Action filter)
    {
        ChangeFilters(() =>
        {
            SearchText = string.Empty;
            ResetFilters();
            filter();
        });
        Services.Navigation.GoTo(StorePage.Products);
    }

    partial void OnCategoryChanged(CategoryOption value) => ApplyFilters();

    partial void OnStatusChanged(Choice<bool?> value) => ApplyFilters();

    partial void OnLevelChanged(Choice<StockLevel?> value) => ApplyFilters();

    partial void OnOnlyMissingCodesChanged(bool value) => ApplyFilters();

    partial void OnBrandChanged(Choice<string?> value) => ApplyFilters();

    partial void OnSupplierChanged(Choice<string?> value) => ApplyFilters();

    [RelayCommand]
    private async Task AddAsync() => await _coordinator.AddAsync(Category?.Id);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private async Task EditAsync() => await _coordinator.EditAsync(Selected!.Family.Id);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private async Task DuplicateAsync()
    {
        var id = Selected!.Family.Id;
        await Services.Guard.RunAsync(AccessRight.EditProducts, "duplicar produtos", async () =>
        {
            var result = await _catalog.DuplicateAsync(id);
            if (result.Succeeded)
            {
                Services.Notifications.ShowSuccess($"{result.Value!.Name} foi criado, com códigos novos e sem estoque.");
            }
            else
            {
                Services.Notifications.ShowError(result.ErrorMessage);
            }
        });
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task ToggleActiveAsync()
    {
        var activates = Selection.All(row => !row.Family.IsActive);
        var count = Selection.Count;
        var ids = Selection.Select(row => row.Family.Id).ToList();
        var done = await Services.Guard.RunAsync(
            activates ? AccessRight.EditProducts : AccessRight.RemoveProducts,
            activates ? "ativar produtos" : "desativar produtos",
            () => _catalog.SetActiveAsync(ids, activates));
        if (!done)
        {
            return;
        }

        Services.Notifications.ShowSuccess((activates, count) switch
        {
            (true, 1) => "Produto ativado.",
            (true, _) => $"{count:N0} produtos ativados.",
            (false, 1) => "Produto desativado: ele continua no histórico, mas não é mais oferecido em vendas nem etiquetas.",
            (false, _) => $"{count:N0} produtos desativados: eles continuam no histórico, mas não são mais oferecidos em vendas nem etiquetas.",
        });
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task DeleteAsync()
    {
        var selected = Selection;
        await Services.Guard.RunAsync(AccessRight.RemoveProducts, "excluir produtos", () => ConfirmDeleteAsync(selected));
    }

    private async Task ConfirmDeleteAsync(IReadOnlyList<ProductRow> selected)
    {
        const string Explanation = "Produtos com vendas ou movimentações de estoque não são apagados: ficam desativados, para preservar o histórico. "
            + "Os demais são excluídos, também do LabelStudio, e isso não pode ser desfeito.";
        var title = selected.Count == 1 ? $"Excluir {selected[0].Name}?" : $"Excluir {selected.Count:N0} produtos?";
        if (await Services.Dialogs.ConfirmAsync(title, Explanation, "Excluir", isDestructive: true))
        {
            Services.Notifications.ShowSuccess(Describe(await _catalog.DeleteAsync([.. selected.Select(row => row.Family.Id)])));
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void PrintLabels() => _coordinator.PrintLabels([.. Selection.SelectMany(row => CatalogCoordinator.WithFamily(row.Family))]);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private Task EnterStockAsync() => MoveStockAsync(StockAction.Entry);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private Task RemoveStockAsync() => MoveStockAsync(StockAction.Exit);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private Task AdjustStockAsync() => MoveStockAsync(StockAction.Adjustment);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private void ShowMovements() => _movements.ShowFamily(Selected!.Family);

    [RelayCommand]
    private async Task GenerateCodesAsync() => await Services.Guard.RunAsync(AccessRight.EditProducts, "gerar códigos de produtos", ConfirmGenerateCodesAsync);

    private async Task ConfirmGenerateCodesAsync()
    {
        if (await Services.Dialogs.ConfirmAsync(
            "Gerar os códigos que faltam?",
            "Produtos sem código recebem um da numeração da loja, e os que repetem o código de outro ficam com um novo. Entre os repetidos, o mais "
                + "antigo mantém o código. Etiquetas já coladas nas peças que mudarem de código precisarão ser impressas de novo.",
            "Gerar códigos"))
        {
            var changed = await _catalog.GenerateMissingCodesAsync();
            Services.Notifications.ShowSuccess(changed == 1 ? "1 item recebeu código." : $"{changed:N0} itens receberam código.");
        }
    }

    private Task MoveStockAsync(StockAction action) =>
        _coordinator.MoveStockAsync(action, [.. CatalogCoordinator.WithFamily(Selected!.Family).Where(variation => variation.IsActive)]);

    private static string Describe(CatalogRemoval removal)
    {
        var deleted = removal.Deleted == 1 ? "Produto excluído." : $"{removal.Deleted:N0} produtos excluídos.";
        var deactivated = removal.Deactivated == 1
            ? "Produto desativado, porque tem histórico."
            : $"{removal.Deactivated:N0} produtos desativados, porque têm histórico.";
        return removal switch
        {
            { Deactivated: 0 } => deleted,
            { Deleted: 0 } => deactivated,
            _ => $"{deleted} {deactivated}",
        };
    }
}
