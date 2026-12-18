using System.Collections;
using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Editing;
using LabelStudio.Application.Services;
using LabelStudio.Desktop.Services;
using LabelStudio.Desktop.ViewModels.Dialogs;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.ViewModels;

/// <summary>Cadastro de produtos.</summary>
public sealed partial class ProductsViewModel : PageViewModel
{
    private readonly IProductService _products;
    private readonly LabelEditingSession _session;
    private readonly DialogService _dialogs;
    private readonly NotificationService _notifications;
    private readonly NavigationService _navigation;
    private readonly AccessGuard _guard;

    public ProductsViewModel(
        IProductService products,
        LabelEditingSession session,
        DialogService dialogs,
        NotificationService notifications,
        NavigationService navigation,
        AccessGuard guard)
    {
        _guard = guard;
        _products = products;
        _session = session;
        _dialogs = dialogs;
        _notifications = notifications;
        _navigation = navigation;
        products.Changed += async (_, _) => await LoadAsync();
    }

    /// <summary>Pede à tela que leve o foco à pesquisa.</summary>
    public event EventHandler? SearchFocusRequested;

    public ObservableCollection<Product> Items { get; } = [];

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsCatalogEmpty { get; private set; }

    [ObservableProperty]
    public partial bool HasNoMatches { get; private set; }

    [ObservableProperty]
    public partial string CountText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(SelectionText))]
    [NotifyCanExecuteChangedFor(nameof(EditCommand), nameof(DuplicateCommand), nameof(DeleteCommand), nameof(UseCommand))]
    public partial IReadOnlyList<Product> Selection { get; private set; } = [];

    public bool HasSelection => Selection.Count > 0;

    public string SelectionText => Selection.Count switch
    {
        0 => string.Empty,
        1 => "1 selecionado",
        var count => $"{count} selecionados",
    };

    public override Task ActivateAsync() => LoadAsync();

    public override bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if (key == Key.F && modifiers == ModifierKeys.Control)
        {
            SearchFocusRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        return false;
    }

    /// <summary>Recebe a seleção da tabela, que o WPF não permite vincular diretamente.</summary>
    public void SetSelection(IList selected) => Selection = [.. selected.Cast<Product>()];

    partial void OnSearchTextChanged(string value) => _ = LoadAsync();

    [RelayCommand]
    private Task AddAsync() => EditAsync(new Product());

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private Task EditAsync() => EditAsync(Selection[0]);

    private bool HasOneSelected() => Selection.Count == 1;

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private async Task DuplicateAsync()
    {
        var id = Selection[0].Id;
        await _guard.RunAsync(AccessRight.EditProducts, "duplicar produtos", async () =>
        {
            var result = await _products.DuplicateAsync(id);
            if (result.Succeeded)
            {
                _notifications.ShowSuccess($"{result.Value!.Name} foi criado, sem os códigos, que são exclusivos de cada produto.");
            }
            else
            {
                _notifications.ShowError(result.ErrorMessage);
            }
        });
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task DeleteAsync()
    {
        var selected = Selection;
        await _guard.RunAsync(AccessRight.RemoveProducts, "excluir produtos", () => ConfirmDeleteAsync(selected));
    }

    private async Task ConfirmDeleteAsync(IReadOnlyList<Product> selected)
    {
        const string Explanation = "Esta ação não pode ser desfeita. Etiquetas já criadas não mudam, e um produto com vendas ou movimentações de "
            + "estoque no StockManager é apenas desativado.";
        var message = selected.Count == 1
            ? $"{selected[0].Name} será excluído do cadastro. {Explanation}"
            : $"{selected.Count} produtos serão excluídos do cadastro. {Explanation}";
        var title = selected.Count == 1 ? "Excluir o produto?" : "Excluir os produtos?";
        if (await _dialogs.ConfirmAsync(title, message, "Excluir", isDestructive: true))
        {
            _notifications.ShowSuccess(Describe(await _products.DeleteAsync([.. selected.Select(product => product.Id)])));
        }
    }

    private static string Describe(CatalogRemoval removal)
    {
        var deleted = removal.Deleted == 1 ? "Produto excluído." : $"{removal.Deleted} produtos excluídos.";
        var deactivated = removal.Deactivated == 1
            ? "Produto desativado, porque tem histórico no StockManager."
            : $"{removal.Deactivated} produtos desativados, porque têm histórico no StockManager.";
        return removal switch
        {
            { Deactivated: 0 } => deleted,
            { Deleted: 0 } => deactivated,
            _ => $"{deleted} {deactivated}",
        };
    }

    /// <summary>Leva os produtos selecionados para a etiqueta em edição, um por etiqueta.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Use()
    {
        _session.FillWith([.. Selection.Select(product => LabelContent.FromProduct(product))], append: false);
        _navigation.GoTo(AppPage.Editor);
    }

    private async Task EditAsync(Product product) =>
        await _guard.RunAsync(AccessRight.EditProducts, product.Id == 0 ? "cadastrar produtos" : "alterar produtos", async () =>
        {
            if (await _dialogs.ShowAsync(new ProductDialogViewModel(product, _products)) is { } saved)
            {
                _notifications.ShowSuccess(product.Id == 0 ? $"{saved.Name} foi cadastrado." : $"{saved.Name} foi atualizado.");
            }
        });

    private async Task LoadAsync()
    {
        var text = SearchText;
        var found = await _products.SearchAsync(text);
        if (text != SearchText)
        {
            return;
        }

        Items.Clear();
        foreach (var product in found)
        {
            Items.Add(product);
        }

        Selection = [];
        IsCatalogEmpty = found.Count == 0 && text.Length == 0;
        HasNoMatches = found.Count == 0 && text.Length > 0;
        CountText = found.Count == 1 ? "1 produto" : $"{found.Count:N0} produtos";
    }
}
