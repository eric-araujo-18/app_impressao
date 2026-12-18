using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;

namespace StockManager.Desktop.ViewModels;

/// <summary>Um produto na lista de etiquetas, com os preços que vão impressos.</summary>
public sealed partial class LabelRow(Product product, decimal quantity) : ObservableObject
{
    public Product Product { get; private set; } = product;

    public string Name => Product.FullName;

    public string Code => Product.Barcode.Length > 0 ? Product.Barcode : Product.Code;

    public string StockText => BrazilianFormat.Quantity(Product.Stock);

    /// <summary>Quantas etiquetas imprimir.</summary>
    [ObservableProperty]
    public partial decimal? Quantity { get; set; } = quantity;

    /// <summary>Preço de varejo que sai na etiqueta, conforme as opções da lista; traço quando ela sai sem ele.</summary>
    [ObservableProperty]
    public partial string PriceText { get; private set; } = string.Empty;

    /// <summary>Preço de atacado que sai na etiqueta; traço quando o produto não tem ou ela sai sem ele.</summary>
    [ObservableProperty]
    public partial string WholesaleText { get; private set; } = string.Empty;

    /// <summary>Etiquetas pedidas, sem frações nem valores negativos.</summary>
    internal decimal Requested => Math.Max(0, decimal.Truncate(Quantity ?? 0));

    public override string ToString() => Name;

    internal void Show(bool usesPromotionalPrice, bool hidesPrice, bool hidesWholesalePrice)
    {
        var price = usesPromotionalPrice && Product.PromotionalPrice is { } promotional ? promotional : Product.Price;
        PriceText = BrazilianFormat.Money(hidesPrice ? null : price);
        WholesaleText = BrazilianFormat.Money(hidesWholesalePrice ? null : Product.Family?.WholesalePrice);
    }

    /// <summary>O produto mudou no cadastro: nome, código, preços ou estoque.</summary>
    internal void Replace(Product current)
    {
        Product = current;
        OnPropertyChanged(nameof(Product));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Code));
        OnPropertyChanged(nameof(StockText));
    }
}

/// <summary>
/// Etiquetas dos produtos. A lista é montada pela pesquisa, pelo leitor de código de barras ou pelo botão Etiquetas das telas de Produtos
/// e de Estoque, com quantas etiquetas imprimir de cada produto. O LabelStudio recebe a lista e abre com ela: lá se escolhem o modelo, a
/// folha ou o rolo e a impressora. Ele lê nome, código e preços do cadastro na hora de imprimir.
/// </summary>
public sealed partial class LabelsViewModel : StorePageViewModel
{
    private readonly ICatalogService _catalog;
    private readonly ILabelRequestService _requests;
    private readonly ICompanionApp _companion;
    private readonly TimeProvider _clock;
    private int _refresh;

    public LabelsViewModel(ICatalogService catalog, ILabelRequestService requests, ICompanionApp companion, PageServices services, TimeProvider clock)
        : base(services)
    {
        _catalog = catalog;
        _requests = requests;
        _companion = companion;
        _clock = clock;
        Finder = new ProductFinder(catalog, () => Today);
        Finder.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ProductFinder.Selected))
            {
                AddSelectedCommand.NotifyCanExecuteChanged();
            }
        };
        Rows.CollectionChanged += OnRowsChanged;
        Summarize();
    }

    /// <summary>Pede à tela que leve o foco à pesquisa, pronta para o próximo produto.</summary>
    public event EventHandler? SearchFocusRequested;

    /// <summary>Pesquisa dos produtos, pelo nome ou pelo código de barras.</summary>
    public ProductFinder Finder { get; }

    public ObservableCollection<LabelRow> Rows { get; } = [];

    public bool HasRows => Rows.Count > 0;

    /// <summary>Quantas etiquetas entram do próximo produto.</summary>
    [ObservableProperty]
    public partial decimal? Quantity { get; set; } = 1;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveRowCommand))]
    public partial LabelRow? SelectedRow { get; set; }

    /// <summary>O padrão é o preço de venda: a etiqueta continua na peça depois que a promoção acaba.</summary>
    [ObservableProperty]
    public partial bool UsesPromotionalPrice { get; set; }

    /// <summary>As etiquetas saem sem o preço de varejo, mesmo que o modelo tenha o campo.</summary>
    [ObservableProperty]
    public partial bool HidesPrice { get; set; }

    /// <summary>As etiquetas saem sem o preço de atacado, mesmo que o modelo tenha o campo.</summary>
    [ObservableProperty]
    public partial bool HidesWholesalePrice { get; set; }

    /// <summary>Algum produto da lista tem preço promocional.</summary>
    [ObservableProperty]
    public partial bool HasPromotions { get; private set; }

    /// <summary>Quantos produtos e quantas etiquetas a lista tem.</summary>
    [ObservableProperty]
    public partial string TotalText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Error { get; private set; } = string.Empty;

    private bool HasSelectedMatch => Finder.Selected is not null;

    private bool HasSelectedRow => SelectedRow is not null;

    private DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    public override async Task ActivateAsync()
    {
        await base.ActivateAsync();
        SearchFocusRequested?.Invoke(this, EventArgs.Empty);
    }

    public override bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if (modifiers == ModifierKeys.None && key == Key.F2)
        {
            return Run(SendCommand);
        }

        if (modifiers == ModifierKeys.Control && key == Key.F)
        {
            SearchFocusRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        return base.HandleShortcut(key, modifiers);
    }

    /// <summary>Quem estava usando saiu: a lista começa vazia para a próxima pessoa.</summary>
    public override void Abandon()
    {
        ClearRows();
        Quantity = 1;
        UsesPromotionalPrice = false;
        HidesPrice = false;
        HidesWholesalePrice = false;
        Error = string.Empty;
        Finder.Reset();
    }

    /// <summary>Acrescenta à lista os produtos marcados em outra tela, uma etiqueta de cada; os que já estão nela continuam como estão.</summary>
    /// <returns>Quantos entraram na lista.</returns>
    public int Add(IReadOnlyList<Product> products)
    {
        ArgumentNullException.ThrowIfNull(products);
        var added = 0;
        foreach (var product in products.Where(product => product.IsAvailable))
        {
            if (Rows.All(row => row.Product.Id != product.Id))
            {
                Rows.Add(new LabelRow(product, 1));
                added++;
            }
        }

        Error = string.Empty;
        return added;
    }

    /// <summary>
    /// Procura pelo texto digitado e acrescenta o produto quando ele é um só, como acontece com o leitor de código de barras. Com vários
    /// encontrados, a lista recebe o foco para a escolha.
    /// </summary>
    /// <returns>Verdadeiro quando um produto entrou na lista.</returns>
    public async Task<bool> AddTypedAsync() => await Finder.FindTypedAsync() is { } product && Add(product);

    protected override async Task LoadAsync()
    {
        await Finder.RefreshAsync();
        await RefreshRowsAsync();
    }

    private bool Add(Product product)
    {
        if (!product.IsAvailable)
        {
            Finder.Message = $"\"{product.FullName}\" está desativado. Reative-o em Produtos para imprimir etiquetas.";
            return false;
        }

        var quantity = Quantity is >= 1 and { } typed ? decimal.Truncate(typed) : 1;
        var row = Rows.FirstOrDefault(row => row.Product.Id == product.Id);
        if (row is null)
        {
            row = new LabelRow(product, quantity);
            Rows.Add(row);
        }
        else
        {
            row.Quantity = (row.Quantity ?? 0) + quantity;
        }

        SelectedRow = row;
        Quantity = 1;
        Error = string.Empty;
        Finder.Reset();
        return true;
    }

    /// <summary>Os produtos da lista podem ter mudado no cadastro; os excluídos e os desativados saem dela.</summary>
    private async Task RefreshRowsAsync()
    {
        var request = ++_refresh;
        var families = new Dictionary<int, ProductFamily?>();
        foreach (var familyId in Rows.Select(row => row.Product.FamilyId).Distinct().ToList())
        {
            families[familyId] = await _catalog.FindAsync(familyId);
        }

        if (request != _refresh)
        {
            return;
        }

        var removed = new List<string>();
        foreach (var row in Rows.ToList())
        {
            // Os que entraram durante a leitura já vieram do cadastro agora.
            if (!families.TryGetValue(row.Product.FamilyId, out var family))
            {
                continue;
            }

            if (family?.Variations.Find(variation => variation.Id == row.Product.Id) is { } current)
            {
                current.Family ??= family;
                if (current.IsAvailable)
                {
                    row.Replace(current);
                    continue;
                }
            }

            removed.Add(row.Name);
            Rows.Remove(row);
        }

        ShowPrices();
        Summarize();
        if (removed.Count > 0)
        {
            Services.Notifications.ShowInfo(removed.Count == 1
                ? $"\"{removed[0]}\" saiu da lista de etiquetas: foi excluído ou desativado."
                : $"{removed.Count} produtos saíram da lista de etiquetas: foram excluídos ou desativados.");
        }
    }

    /// <summary>Esvazia a lista. Uma limpeza não informa quais itens saíram, então eles deixam de ser acompanhados antes.</summary>
    private void ClearRows()
    {
        foreach (var row in Rows)
        {
            row.PropertyChanged -= OnRowChanged;
        }

        Rows.Clear();
    }

    private void ShowPrices()
    {
        foreach (var row in Rows)
        {
            row.Show(UsesPromotionalPrice, HidesPrice, HidesWholesalePrice);
        }
    }

    private void Summarize()
    {
        var total = Rows.Sum(row => row.Requested);
        TotalText = Rows.Count == 0
            ? "Lista vazia"
            : $"{Plural(Rows.Count, "produto", "produtos")} · {Plural(total, "etiqueta", "etiquetas")}";
        HasPromotions = Rows.Any(row => row.Product.PromotionalPrice is not null);
    }

    private static string Plural(decimal count, string one, string many) => $"{BrazilianFormat.Quantity(count)} {(count == 1 ? one : many)}";

    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var row in e.NewItems?.OfType<LabelRow>() ?? [])
        {
            row.PropertyChanged += OnRowChanged;
            row.Show(UsesPromotionalPrice, HidesPrice, HidesWholesalePrice);
        }

        foreach (var row in e.OldItems?.OfType<LabelRow>() ?? [])
        {
            row.PropertyChanged -= OnRowChanged;
        }

        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            SelectedRow = null;
        }

        OnPropertyChanged(nameof(HasRows));
        SendCommand.NotifyCanExecuteChanged();
        ClearListCommand.NotifyCanExecuteChanged();
        SetOneEachCommand.NotifyCanExecuteChanged();
        MatchStockCommand.NotifyCanExecuteChanged();
        Summarize();
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(LabelRow.Quantity) or nameof(LabelRow.Product))
        {
            Summarize();
        }
    }

    partial void OnUsesPromotionalPriceChanged(bool value) => ShowPrices();

    partial void OnHidesPriceChanged(bool value) => ShowPrices();

    partial void OnHidesWholesalePriceChanged(bool value) => ShowPrices();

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

    [RelayCommand(CanExecute = nameof(HasSelectedRow))]
    private void RemoveRow(LabelRow? row)
    {
        if ((row ?? SelectedRow) is { } removed)
        {
            var index = Rows.IndexOf(removed);
            Rows.Remove(removed);
            SelectedRow = Rows.Count == 0 ? null : Rows[Math.Min(index, Rows.Count - 1)];
        }
    }

    [RelayCommand(CanExecute = nameof(HasRows))]
    private async Task ClearListAsync()
    {
        if (await Services.Dialogs.ConfirmAsync("Limpar a lista de etiquetas?", "Os produtos saem da lista. Nada é impresso.", "Limpar", isDestructive: true))
        {
            ClearRows();
            Error = string.Empty;
            SearchFocusRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Uma etiqueta de cada produto da lista.</summary>
    [RelayCommand(CanExecute = nameof(HasRows))]
    private void SetOneEach()
    {
        foreach (var row in Rows)
        {
            row.Quantity = 1;
        }
    }

    /// <summary>Uma etiqueta para cada peça em estoque.</summary>
    [RelayCommand(CanExecute = nameof(HasRows))]
    private void MatchStock()
    {
        foreach (var row in Rows)
        {
            row.Quantity = Math.Max(0, decimal.Ceiling(row.Product.Stock));
        }
    }

    /// <summary>Envia a lista ao LabelStudio, que abre com as etiquetas prontas para escolher o modelo e imprimir.</summary>
    [RelayCommand(CanExecute = nameof(HasRows))]
    private async Task SendAsync()
    {
        var total = Rows.Sum(row => row.Requested);
        if (total > LabelDocumentValidator.MaxContents)
        {
            Error = $"A lista tem {BrazilianFormat.Quantity(total)} etiquetas, e o limite é de {BrazilianFormat.Quantity(LabelDocumentValidator.MaxContents)} " +
                "por vez. Envie em partes.";
            return;
        }

        var sent = Rows.ToList();
        var result = await _requests.SendAsync(
        [
            .. sent.Select(row => new LabelRequestItem
            {
                ProductPublicId = row.Product.PublicId,
                Quantity = (int)row.Requested,
                UsesPromotionalPrice = UsesPromotionalPrice,
                HidesPrice = HidesPrice,
                HidesWholesalePrice = HidesWholesalePrice,
            }),
        ]);
        Error = result.ErrorMessage;
        if (!result.Succeeded)
        {
            return;
        }

        ClearRows();
        Services.Notifications.ShowSuccess(
            $"{Plural(total, "etiqueta enviada", "etiquetas enviadas")} ao {_companion.Name}: escolha o modelo, confira e imprima por lá.",
            "Recuperar a lista",
            () => Restore(sent));
    }

    /// <summary>Traz de volta a lista enviada, para mandar de novo ou corrigir.</summary>
    private void Restore(IReadOnlyList<LabelRow> sent)
    {
        foreach (var row in sent.Where(row => Rows.All(current => current.Product.Id != row.Product.Id)))
        {
            Rows.Add(row);
        }
    }

    [RelayCommand]
    private void OpenLabelStudio()
    {
        if (!_companion.Open())
        {
            Services.Notifications.ShowError($"O {_companion.Name} não foi encontrado neste computador. Instale a versão que traz os dois aplicativos.");
        }
    }
}
