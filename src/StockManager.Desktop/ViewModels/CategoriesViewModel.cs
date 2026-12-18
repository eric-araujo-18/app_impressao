using System.Globalization;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.Controls;
using StockManager.Desktop.Services;
using StockManager.Desktop.ViewModels.Dialogs;

namespace StockManager.Desktop.ViewModels;

/// <summary>Categoria com os números dos produtos que tem. Os de uma categoria principal incluem as subcategorias.</summary>
/// <param name="Category">Nulo na linha que reúne os produtos sem categoria.</param>
/// <param name="Summary">Números somados.</param>
public sealed record CategoryRow(Category? Category, CategorySummary Summary)
{
    public string Name => Category?.Name ?? "Sem categoria";

    public string FullName => Category?.FullName ?? Name;

    public bool IsChild => Category?.ParentId is not null;

    public int Products => Summary.Products;

    public int Variations => Summary.Variations;

    public string Stock => BrazilianFormat.Quantity(Summary.Stock);

    public string CostValue => BrazilianFormat.Money(Summary.CostValue);

    public string SaleValue => BrazilianFormat.Money(Summary.SaleValue);

    public string Status => Category switch
    {
        null => string.Empty,
        { IsActive: true } => "Ativa",
        _ => "Desativada",
    };

    public BadgeTone Tone => Category?.IsActive == true ? BadgeTone.Success : BadgeTone.Neutral;

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => FullName;
}

/// <summary>Categorias e subcategorias, com a quantidade e o valor do que há em cada uma.</summary>
public sealed partial class CategoriesViewModel(
    ICategoryService categories,
    ICatalogService catalog,
    CatalogCoordinator coordinator,
    ProductsViewModel products,
    PageServices services) : ListPageViewModel<CategoryRow>(services, new ListNoun("categoria", "categorias", IsFeminine: true), int.MaxValue)
{
    public string ToggleActiveText => Selected?.Category is { IsActive: false } ? "Ativar" : "Desativar";

    /// <summary>O valor a custo só aparece para quem pode ver custos.</summary>
    public bool ShowsCosts => Services.Access.UserHas(AccessRight.ViewCosts);

    protected override IReadOnlyList<IRelayCommand> SelectionCommands =>
        [EditCommand, AddChildCommand, ToggleActiveCommand, DeleteCommand, ShowProductsCommand];

    private bool HasCategory => Selected?.Category is not null;

    private bool HasMainCategory => Selected?.Category is { ParentId: null };

    public override bool HandleShortcut(Key key, ModifierKeys modifiers) =>
        key == Key.N && modifiers == ModifierKeys.Control ? Run(AddCommand) : base.HandleShortcut(key, modifiers);

    protected override object GetKey(CategoryRow item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Category?.Id ?? 0;
    }

    protected override async Task<PagedResult<CategoryRow>> FetchAsync(PageRequest page)
    {
        var all = await categories.GetAllAsync();
        var summaries = await categories.GetSummariesAsync();
        var rows = all
            .Select(category => new CategoryRow(category, Sum(summaries, [category.Id, .. GetChildren(all, category.Id)])))
            .Where(row => Contains(row.FullName, SearchText))
            .ToList();
        if (summaries.FirstOrDefault(summary => summary.CategoryId is null) is { } others && all.Count > 0 && SearchText.Length == 0)
        {
            rows.Add(new CategoryRow(null, others));
        }

        return new PagedResult<CategoryRow>(rows, rows.Count);
    }

    protected override void OnSelectionUpdated() => OnPropertyChanged(nameof(ToggleActiveText));

    protected override Task OnLoadedAsync()
    {
        OnPropertyChanged(nameof(ShowsCosts));
        return Task.CompletedTask;
    }

    private static IEnumerable<int> GetChildren(IReadOnlyList<Category> all, int id) =>
        all.Where(category => category.ParentId == id).Select(category => category.Id);

    private static CategorySummary Sum(IReadOnlyList<CategorySummary> summaries, IReadOnlyList<int> ids)
    {
        var included = summaries.Where(summary => summary.CategoryId is { } id && ids.Contains(id)).ToList();
        return new CategorySummary(
            ids[0],
            included.Sum(summary => summary.Products),
            included.Sum(summary => summary.Variations),
            included.Sum(summary => summary.Stock),
            included.Sum(summary => summary.CostValue),
            included.Sum(summary => summary.SaleValue));
    }

    private static bool Contains(string name, string text) => text.Trim().Length == 0
        || MeasurementText.Culture.CompareInfo.IndexOf(name, text.Trim(), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    [RelayCommand]
    private Task AddAsync() => SaveAsync(new Category());

    /// <summary>Cria uma subcategoria da categoria escolhida.</summary>
    [RelayCommand(CanExecute = nameof(HasMainCategory))]
    private Task AddChildAsync() => SaveAsync(new Category { ParentId = Selected!.Category!.Id });

    [RelayCommand(CanExecute = nameof(HasCategory))]
    private Task EditAsync() => SaveAsync(Selected!.Category!);

    [RelayCommand]
    private async Task AddSuggestedAsync()
    {
        if (await Services.Guard.RunAsync(AccessRight.EditProducts, "criar categorias", () => categories.AddSuggestedAsync()))
        {
            Services.Notifications.ShowSuccess("Categorias criadas. Renomeie ou exclua as que não usar.");
        }
    }

    [RelayCommand(CanExecute = nameof(HasCategory))]
    private async Task ToggleActiveAsync() => await Services.Guard.RunAsync(AccessRight.EditProducts, "ativar e desativar categorias", ChangeActiveAsync);

    [RelayCommand(CanExecute = nameof(HasCategory))]
    private async Task DeleteAsync() => await Services.Guard.RunAsync(AccessRight.RemoveProducts, "excluir categorias", ConfirmDeleteAsync);

    private async Task ChangeActiveAsync()
    {
        var category = Selected!.Category!;
        var changed = new Category
        {
            Id = category.Id,
            PublicId = category.PublicId,
            CreatedAtUtc = category.CreatedAtUtc,
            Name = category.Name,
            ParentId = category.ParentId,
            IsActive = !category.IsActive,
        };
        var result = await categories.SaveAsync(changed);
        if (!result.Succeeded)
        {
            Services.Notifications.ShowError(result.ErrorMessage);
            return;
        }

        Services.Notifications.ShowSuccess(changed.IsActive
            ? $"{category.Name} foi ativada."
            : $"{category.Name} foi desativada: os produtos continuam nela, mas ela não é mais oferecida para novos.");
    }

    private async Task ConfirmDeleteAsync()
    {
        var category = Selected!.Category!;
        var all = await categories.GetAllAsync();
        if (all.Any(other => other.ParentId == category.Id))
        {
            await Services.Dialogs.AlertAsync(
                "Esta categoria tem subcategorias", $"Exclua ou mude de lugar as subcategorias de {category.Name} antes de excluí-la.");
            return;
        }

        var products = (await catalog.SearchAsync(new CatalogFilter { CategoryId = category.Id }, new PageRequest(0, 1))).TotalCount;
        CategoryOption? destination = CategoryOption.None;
        if (products > 0)
        {
            destination = await Services.Dialogs.ShowAsync(new CategoryDeleteDialogViewModel(
                category.FullName,
                products,
                [CategoryOption.None, .. all.Where(other => other.Id != category.Id).Select(other => new CategoryOption(other.FullName, other.Id))]));
        }
        else if (!await Services.Dialogs.ConfirmAsync(
            $"Excluir {category.FullName}?", "Nenhum produto usa esta categoria. Isso não pode ser desfeito.", "Excluir", isDestructive: true))
        {
            destination = null;
        }

        if (destination is null)
        {
            return;
        }

        var result = await categories.DeleteAsync(category.Id, destination.Id);
        if (result.Succeeded)
        {
            Services.Notifications.ShowSuccess($"{category.Name} foi excluída.");
        }
        else
        {
            Services.Notifications.ShowError(result.ErrorMessage);
        }
    }

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private void ShowProducts() => products.ShowCategory(
        Selected!.Category is { } category ? new CategoryOption(category.FullName, category.Id) : CategoryOption.None);

    private async Task SaveAsync(Category category)
    {
        if (await coordinator.EditCategoryAsync(category) is { } saved)
        {
            Services.Notifications.ShowSuccess(category.Id == 0 ? $"{saved.Name} foi criada." : $"{saved.Name} foi atualizada.");
        }
    }
}
