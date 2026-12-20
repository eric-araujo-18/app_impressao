using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.Services;
using StockManager.Desktop.ViewModels.Dialogs;

namespace StockManager.Desktop.ViewModels;

/// <summary>
/// Formulário da tela de Produtos, com os campos da planilha de estoque da loja e a entrada de mercadoria: o estoque atual, a compra e o
/// estoque final aparecem antes de gravar. Novo limpa, Cadastrar grava um produto novo e Alterar grava o produto escolhido na lista.
/// Tamanhos e cores, promoção e foto ficam na janela completa do produto.
/// </summary>
public sealed partial class ProductFormViewModel : ObservableObject
{
    private static readonly HashSet<string> DataFields =
    [
        nameof(Barcode), nameof(Name), nameof(Unit), nameof(Brand), nameof(Supplier), nameof(Cost), nameof(Price), nameof(WholesalePrice),
        nameof(WholesaleMinimum), nameof(MinimumStock), nameof(Notes),
    ];

    private readonly ICatalogService _catalog;
    private readonly IStockService _stock;
    private readonly ISettingsService _settings;
    private readonly CatalogCoordinator _coordinator;
    private readonly PageServices _services;
    private ProductFamily? _family;
    private bool _isFilling;
    private bool _isPricing;
    private bool _dataChanged;

    public ProductFormViewModel(
        ICatalogService catalog, IStockService stock, ISettingsService settings, CatalogCoordinator coordinator, PageServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _catalog = catalog;
        _stock = stock;
        _settings = settings;
        _coordinator = coordinator;
        _services = services;
        Unit = Units[0];
        Fill(null);
    }

    /// <summary>O formulário voltou a ser de um produto novo.</summary>
    public event EventHandler? Cleared;

    /// <summary>Pede à tela que leve o foco ao código de barras, para ler o próximo produto.</summary>
    public event EventHandler? FocusRequested;

    public static IReadOnlyList<Choice<MeasureUnit>> Units => ProductEditorViewModel.Units;

    /// <summary>Produto mostrado; nulo quando o formulário é de um produto novo.</summary>
    public ProductFamily? Family => _family;

    public bool IsNew => _family is null;

    /// <summary>Produto sem tamanhos nem cores: o código de barras e o estoque são os dele mesmo.</summary>
    public bool IsSimple => _family is not { HasGrid: true };

    public string Heading => _family?.Name ?? "Novo produto";

    public string HeadingNote => _family switch
    {
        null => "Preencha os campos e clique em Cadastrar.",
        { HasGrid: true } family =>
            $"Código {family.Code} · {family.Variations.Count} tamanhos e cores, cada um com o seu código de barras e o seu estoque.",
        var family => $"Código {family.Code}. Mude o que precisar e clique em Alterar.",
    };

    /// <summary>Falso para quem não pode ver custos: o preço de compra e o lucro somem, e o valor gravado fica como está.</summary>
    [ObservableProperty]
    public partial bool ShowsCosts { get; private set; }

    /// <summary>Marcas, fornecedores e outros valores já usados, para escolher sem digitar.</summary>
    [ObservableProperty]
    public partial CatalogSuggestions? Suggestions { get; set; }

    /// <summary>O que aparece no código de barras em branco.</summary>
    public string BarcodeWatermark => IsSimple ? _settings.Current.Store.GeneratesBarcodes ? "Automático" : "Opcional" : "Em cada tamanho e cor";

    [ObservableProperty]
    public partial string Barcode { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuantityDecimals))]
    public partial Choice<MeasureUnit> Unit { get; set; }

    [ObservableProperty]
    public partial string Brand { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Supplier { get; set; } = string.Empty;

    /// <summary>Preço de compra, por unidade.</summary>
    [ObservableProperty]
    public partial decimal? Cost { get; set; }

    /// <summary>Preço de varejo.</summary>
    [ObservableProperty]
    public partial decimal? Price { get; set; }

    /// <summary>Lucro sobre o preço de compra. Digitado, calcula o preço de varejo.</summary>
    [ObservableProperty]
    public partial decimal? ProfitPercent { get; set; }

    [ObservableProperty]
    public partial decimal? WholesalePrice { get; set; }

    /// <summary>Quantidade a partir da qual o atacado vale sozinho, na venda.</summary>
    [ObservableProperty]
    public partial decimal? WholesaleMinimum { get; set; }

    [ObservableProperty]
    public partial decimal? MinimumStock { get; set; }

    /// <summary>Outras informações sobre o produto.</summary>
    [ObservableProperty]
    public partial string Notes { get; set; } = string.Empty;

    /// <summary>Quantidade comprada que entra no estoque; com <see cref="IsRemoval"/>, a que sai.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuantityLabel), nameof(Sign))]
    public partial decimal? Quantity { get; set; }

    /// <summary>A quantidade sai do estoque em vez de entrar.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuantityLabel), nameof(Sign), nameof(UsesDocument))]
    public partial bool IsRemoval { get; set; }

    /// <summary>Número da nota fiscal da compra.</summary>
    [ObservableProperty]
    public partial string Document { get; set; } = string.Empty;

    /// <summary>Depois de cadastrar, os campos ficam preenchidos para o próximo produto, menos o código de barras.</summary>
    [ObservableProperty]
    public partial bool KeepsFields { get; set; }

    [ObservableProperty]
    public partial string CurrentStockText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string FinalStockText { get; private set; } = string.Empty;

    /// <summary>O que impediu a última gravação.</summary>
    [ObservableProperty]
    public partial string Error { get; private set; } = string.Empty;

    /// <summary>Aviso de que outro produto foi escolhido na lista enquanto este tinha alterações sem gravar.</summary>
    [ObservableProperty]
    public partial string PendingText { get; private set; } = string.Empty;

    /// <summary>Há algo digitado que ainda não foi gravado.</summary>
    [ObservableProperty]
    public partial bool HasChanges { get; private set; }

    public string QuantityLabel => IsRemoval ? "Retirar" : IsNew ? "Estoque inicial" : "Compras";

    public string Sign => IsRemoval ? "−" : "+";

    /// <summary>A nota fiscal é de uma compra: na retirada, não se aplica.</summary>
    public bool UsesDocument => !IsRemoval;

    public int QuantityDecimals => Unit.Value.AllowsFractions() ? 3 : 0;

    private decimal CurrentStock => _family?.Stock ?? 0;

    /// <summary>Mostra um produto da lista. Se o formulário tiver alterações sem gravar, elas ficam e um aviso explica.</summary>
    /// <returns>Falso quando o formulário ficou como estava.</returns>
    public bool Show(ProductFamily family)
    {
        ArgumentNullException.ThrowIfNull(family);
        if (!HasChanges)
        {
            Fill(family);
            return true;
        }

        if (_family is not { } shown || shown.Id != family.Id)
        {
            PendingText = $"O formulário tem alterações sem gravar{(IsNew ? string.Empty : $" em {Heading}")}. "
                + $"Grave com {(IsNew ? "Cadastrar" : "Alterar")} ou clique em Novo para descartá-las.";
        }
        else if (shown.Version == family.Version)
        {
            // Vendas e movimentações mudam só o saldo: o que foi digitado continua valendo, e o estoque atual se atualiza.
            _family = family;
            PendingText = string.Empty;
            UpdateStock();
        }
        else
        {
            PendingText = $"{Heading} foi alterado em outra janela ou no LabelStudio enquanto você digitava. "
                + "Clique em Novo para descartar o que foi digitado e ver os dados atuais.";
        }

        return false;
    }

    /// <summary>
    /// Relê o produto mostrado quando ele não está marcado na lista, que é o que acontece depois de ele ser excluído, desativado
    /// ou sair dos filtros. Com alterações sem gravar, nada muda.
    /// </summary>
    public async Task ReloadAsync()
    {
        if (_family is not { } shown || HasChanges)
        {
            return;
        }

        var current = await _catalog.FindAsync(shown.Id);
        if (HasChanges || _family?.Id != shown.Id)
        {
            // Algo foi digitado, ou outro produto foi escolhido, enquanto o banco era lido.
            return;
        }

        Fill(current);
        if (current is null)
        {
            Cleared?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Quem estava usando saiu: nada do que foi digitado fica para a próxima pessoa.</summary>
    public void Abandon()
    {
        KeepsFields = false;
        Fill(null);
    }

    /// <summary>Relê as permissões, como quando outra pessoa entra.</summary>
    public void Refresh()
    {
        ShowsCosts = _services.Access.Has(AccessRight.ViewCosts);
        OnPropertyChanged(nameof(BarcodeWatermark));
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_isFilling || e.PropertyName is null)
        {
            return;
        }

        if (DataFields.Contains(e.PropertyName))
        {
            _dataChanged = true;
            Error = string.Empty;
        }

        if (DataFields.Contains(e.PropertyName) || e.PropertyName is nameof(Quantity) or nameof(IsRemoval) or nameof(Document))
        {
            HasChanges = _dataChanged || Quantity is > 0 || Document.Trim().Length > 0;
            if (!HasChanges)
            {
                PendingText = string.Empty;
            }

            UpdateStock();
        }
    }

    partial void OnCostChanged(decimal? value) => Reprice(fromPercent: false);

    partial void OnPriceChanged(decimal? value) => Reprice(fromPercent: false);

    partial void OnProfitPercentChanged(decimal? value) => Reprice(fromPercent: true);

    partial void OnHasChangesChanged(bool value)
    {
        CreateCommand.NotifyCanExecuteChanged();
        UpdateCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Lucro e preço de varejo andam juntos: digitar um calcula o outro.</summary>
    private void Reprice(bool fromPercent)
    {
        if (_isPricing)
        {
            return;
        }

        _isPricing = true;
        if (fromPercent)
        {
            if (Profit.PriceForMarkup(Cost, ProfitPercent) is { } price)
            {
                Price = price;
            }
        }
        else
        {
            ProfitPercent = Profit.MarkupPercent(Cost, Price);
        }

        _isPricing = false;
    }

    private void UpdateStock()
    {
        var quantity = Quantity ?? 0;
        var final = IsRemoval ? CurrentStock - quantity : CurrentStock + quantity;
        var unit = Unit.Value.ToAbbreviation();
        CurrentStockText = $"{BrazilianFormat.Quantity(CurrentStock)} {unit}";
        FinalStockText = $"{BrazilianFormat.Quantity(final)} {unit}";
    }

    /// <summary>Preenche o formulário com o produto, ou o limpa para um novo.</summary>
    private void Fill(ProductFamily? family)
    {
        _isFilling = true;
        _isPricing = true;
        _family = family;
        var only = family is { HasGrid: false } ? family.Variations.FirstOrDefault() : null;
        Barcode = only?.Barcode ?? string.Empty;
        Name = family?.Name ?? string.Empty;
        Unit = Units.FirstOrDefault(unit => unit.Value == family?.Unit) ?? Units[0];
        Brand = family?.Brand ?? string.Empty;
        Supplier = family?.Supplier ?? string.Empty;
        Cost = family?.Cost;
        Price = family?.Price;
        ProfitPercent = Profit.MarkupPercent(Cost, Price);
        WholesalePrice = family?.WholesalePrice;
        WholesaleMinimum = family is { WholesaleMinimum: > 0 } ? family.WholesaleMinimum : null;
        MinimumStock = family is { MinimumStock: > 0 } ? family.MinimumStock : null;
        Notes = family?.Notes ?? string.Empty;
        Quantity = null;
        IsRemoval = false;
        Document = string.Empty;
        Error = string.Empty;
        PendingText = string.Empty;
        _dataChanged = false;
        HasChanges = false;
        _isPricing = false;
        _isFilling = false;
        Refresh();
        UpdateStock();
        OnPropertyChanged(nameof(Family));
        OnPropertyChanged(nameof(IsNew));
        OnPropertyChanged(nameof(IsSimple));
        OnPropertyChanged(nameof(Heading));
        OnPropertyChanged(nameof(HeadingNote));
        OnPropertyChanged(nameof(QuantityLabel));
        OnPropertyChanged(nameof(BarcodeWatermark));
        CreateCommand.NotifyCanExecuteChanged();
        UpdateCommand.NotifyCanExecuteChanged();
        EnterStockCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Depois de cadastrar com "Não limpar campos": o próximo produto começa com os mesmos dados, menos o código de barras.</summary>
    private void KeepForNext()
    {
        _isFilling = true;
        _family = null;
        Barcode = string.Empty;
        Error = string.Empty;
        PendingText = string.Empty;
        _dataChanged = false;
        HasChanges = false;
        _isFilling = false;
        UpdateStock();
        OnPropertyChanged(nameof(Family));
        OnPropertyChanged(nameof(IsNew));
        OnPropertyChanged(nameof(IsSimple));
        OnPropertyChanged(nameof(Heading));
        OnPropertyChanged(nameof(HeadingNote));
        OnPropertyChanged(nameof(QuantityLabel));
        OnPropertyChanged(nameof(BarcodeWatermark));
    }

    /// <summary>Os campos do formulário sobre uma cópia do produto, com as variações dele.</summary>
    private ProductFamily Compose(ProductFamily family)
    {
        family.Category = null;
        family.Name = Name;
        family.Unit = Unit.Value;
        family.Brand = Brand;
        family.Supplier = Supplier;
        if (ShowsCosts)
        {
            family.Cost = Cost;
        }

        family.Price = Price;
        family.WholesalePrice = WholesalePrice;
        family.WholesaleMinimum = WholesaleMinimum ?? 0;
        family.MinimumStock = MinimumStock ?? 0;
        family.Notes = Notes;
        if (!family.HasGrid && family.Variations.Count == 1)
        {
            var only = family.Variations[0];
            only.Barcode = Barcode;
            only.Code = family.Code;
        }

        return family;
    }

    [RelayCommand]
    private async Task NewAsync()
    {
        if (HasChanges && !await _services.Dialogs.ConfirmAsync(
            "Descartar as alterações?", "O que foi digitado no formulário e ainda não foi gravado se perde.", "Descartar", isDestructive: true))
        {
            return;
        }

        Fill(null);
        Cleared?.Invoke(this, EventArgs.Empty);
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Há algo digitado para um produto novo.</summary>
    private bool CanCreate => IsNew && HasChanges;

    /// <summary>Grava um produto novo, com o estoque inicial e a nota fiscal da compra quando informados.</summary>
    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task CreateAsync()
    {
        if (IsRemoval && Quantity is > 0)
        {
            Error = "Um produto novo ainda não tem estoque para retirar. Desmarque Retirar.";
            return;
        }

        await _services.Guard.RunAsync(AccessRight.EditProducts, "cadastrar produtos", async () =>
        {
            var family = Compose(new ProductFamily { Variations = [new Product()] });
            var opening = Quantity is > 0 and { } quantity ? new Dictionary<Guid, decimal> { [family.Variations[0].PublicId] = quantity } : null;
            var result = await _catalog.SaveAsync(family, opening, openingDocument: Document);
            if (!result.Succeeded)
            {
                Error = result.ErrorMessage;
                return;
            }

            _coordinator.AnnounceSaved(result.Value!, isNew: true);
            if (KeepsFields)
            {
                KeepForNext();
            }
            else
            {
                Fill(null);
            }

            Cleared?.Invoke(this, EventArgs.Empty);
            FocusRequested?.Invoke(this, EventArgs.Empty);
        });
    }

    /// <summary>Há alterações no produto escolhido.</summary>
    private bool CanUpdate => !IsNew && HasChanges;

    private bool HasProduct => !IsNew;

    /// <summary>Grava as alterações do produto escolhido e, quando há quantidade, a compra ou a retirada.</summary>
    [RelayCommand(CanExecute = nameof(CanUpdate))]
    private async Task UpdateAsync()
    {
        if (_family is not { } original)
        {
            return;
        }

        if (!HasChanges)
        {
            Error = "Nada mudou no formulário.";
            return;
        }

        var current = original;
        if (_dataChanged)
        {
            var saved = await _services.Guard.RunAsync(AccessRight.EditProducts, "alterar produtos", async () =>
            {
                var result = await _catalog.SaveAsync(Compose(original.Clone()));
                Error = Explain(result);
                return result.Value;
            });
            if (saved is null)
            {
                return;
            }

            current = saved;
        }

        if (Quantity is > 0 && !await MoveStockAsync(current))
        {
            // Os dados, se mudaram, já foram gravados. A quantidade fica no formulário, com o motivo, para corrigir e tentar de novo.
            if (_dataChanged)
            {
                _services.Notifications.ShowInfo($"{current.Name} foi atualizado, mas o estoque não mudou: veja o aviso no formulário.");
                _family = current;
                _dataChanged = false;
                OnPropertyChanged(nameof(Family));
                OnPropertyChanged(nameof(Heading));
                OnPropertyChanged(nameof(HeadingNote));
            }

            return;
        }

        _services.Notifications.ShowSuccess((_dataChanged, Quantity is > 0) switch
        {
            (true, true) => $"{current.Name} foi atualizado, com o estoque.",
            (false, true) => $"Estoque de {current.Name} atualizado.",
            _ => $"{current.Name} foi atualizado.",
        });
        Fill(await _catalog.FindAsync(current.Id) ?? current);
    }

    /// <summary>Lança a compra, ou a retirada, da única variação do produto.</summary>
    /// <returns>Verdadeiro quando o estoque mudou.</returns>
    private async Task<bool> MoveStockAsync(ProductFamily family)
    {
        if (family.HasGrid || family.Variations.Count != 1 || Quantity is not { } quantity)
        {
            Error = "Este produto tem tamanhos e cores: a entrada é feita em cada um, em Tamanhos e cores ou em Estoque.";
            return false;
        }

        var (right, action, entry) = IsRemoval
            ? (AccessRight.StockAdjustments, "registrar saídas de estoque",
                new StockEntry(family.Variations[0].Id, StockMovementKind.Withdrawal, quantity, "Retirada pelo cadastro de produtos"))
            : (AccessRight.StockEntries, "registrar entradas de estoque",
                new StockEntry(
                    family.Variations[0].Id,
                    StockMovementKind.Purchase,
                    quantity,
                    "Compra de fornecedor",
                    Document: Document,
                    SupplierId: family.SupplierId,
                    UnitCost: _services.Access.Has(AccessRight.ViewCosts) ? family.Variations[0].Cost : null));
        var result = await _services.Guard.RunAsync(right, action, async () => await _stock.RegisterAsync(entry));
        Error = result?.ErrorMessage ?? string.Empty;
        return result?.Succeeded == true;
    }

    /// <summary>A mensagem da gravação fala em fechar a janela; no formulário, o caminho é descartar e escolher de novo.</summary>
    private static string Explain(OperationResult result) => result.Issues switch
    {
        [{ Code: "product.changed" }, ..] => "Este produto foi alterado em outra janela ou no LabelStudio depois que você o escolheu. "
            + "Clique em Novo para descartar o que foi digitado e escolha o produto de novo na lista.",
        [{ Code: "product.missing" }, ..] => "Este produto foi excluído. Clique em Novo para descartar o que foi digitado.",
        _ => result.ErrorMessage,
    };

    /// <summary>Entrada de estoque de um produto com tamanhos e cores, escolhendo a variação.</summary>
    [RelayCommand(CanExecute = nameof(HasProduct))]
    private Task EnterStockAsync() =>
        _coordinator.MoveStockAsync(StockAction.Entry, [.. CatalogCoordinator.WithFamily(_family!).Where(variation => variation.IsActive)]);

    /// <summary>Abre a janela completa do produto: tamanhos e cores, promoção, foto e os demais campos.</summary>
    [RelayCommand]
    private async Task OpenEditorAsync()
    {
        if (HasChanges && !await _services.Dialogs.ConfirmAsync(
            "Abrir sem gravar o formulário?",
            "O que foi digitado aqui ainda não foi gravado. Grave antes com " + (IsNew ? "Cadastrar" : "Alterar") + ", ou continue para descartar.",
            "Descartar e abrir",
            isDestructive: true))
        {
            return;
        }

        var saved = _family is { } family
            ? await _coordinator.EditAsync(family.Id)
            : await _coordinator.AddAsync(Compose(new ProductFamily { Variations = [new Product()] }));
        Fill(saved ?? (_family is { } shown ? await _catalog.FindAsync(shown.Id) : null));
    }
}
