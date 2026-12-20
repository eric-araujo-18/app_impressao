using CommunityToolkit.Mvvm.ComponentModel;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>O que o usuário quer fazer com o estoque.</summary>
public enum StockAction
{
    Entry,
    Exit,
    Adjustment,
}

/// <summary>Lançamento de entrada, saída ou ajuste de uma variação.</summary>
public sealed partial class StockEntryDialogViewModel : EditorDialogViewModel<StockEntry>
{
    private readonly StockAction _action;
    private readonly IStockService _stock;

    /// <param name="action">Tipo de lançamento.</param>
    /// <param name="products">Variações entre as quais escolher.</param>
    /// <param name="selected">Variação já escolhida; nulo pede a escolha.</param>
    /// <param name="stock">Serviço de estoque.</param>
    /// <param name="dialogs">Diálogos.</param>
    /// <param name="suppliers">Fornecedores ativos, para as compras.</param>
    /// <param name="showsCost">Verdadeiro para quem vê custos: a compra pede o custo de cada peça.</param>
    public StockEntryDialogViewModel(
        StockAction action,
        IReadOnlyList<Product> products,
        Product? selected,
        IStockService stock,
        DialogService dialogs,
        IReadOnlyList<Supplier>? suppliers = null,
        bool showsCost = false)
        : base(dialogs)
    {
        ArgumentNullException.ThrowIfNull(products);
        _action = action;
        _stock = stock;
        ShowsCost = showsCost;
        Products = products;
        SupplierChoices =
        [
            new(null, "Sem fornecedor"),
            .. (suppliers ?? []).OrderBy(supplier => supplier.Name, StringComparer.CurrentCultureIgnoreCase).Select(supplier => new Choice<int?>(supplier.Id, supplier.Name)),
        ];
        Supplier = SupplierChoices[0];
        Product = selected ?? (products.Count == 1 ? products[0] : null);
        Kinds = action switch
        {
            StockAction.Entry => [StockMovementKind.Purchase, StockMovementKind.InitialStock, StockMovementKind.CustomerReturn],
            StockAction.Exit => [StockMovementKind.Withdrawal, StockMovementKind.Loss, StockMovementKind.Damage],
            _ => [StockMovementKind.Adjustment],
        };
        KindOptions = [.. Kinds.Select(kind => new Choice<StockMovementKind>(kind, Describe(kind)))];
        Kind = KindOptions[0];
        TrackChanges();
    }

    public override string Title => _action switch
    {
        StockAction.Entry => "Entrada de estoque",
        StockAction.Exit => "Saída de estoque",
        _ => "Ajustar saldo",
    };

    public override double Width => 520;

    public IReadOnlyList<Product> Products { get; }

    public bool HasSeveralProducts => Products.Count > 1;

    public bool IsAdjustment => _action == StockAction.Adjustment;

    public IReadOnlyList<Choice<StockMovementKind>> KindOptions { get; }

    public string QuantityLabel => IsAdjustment ? "Quantidade contada" : "Quantidade";

    public string SaveText => _action switch
    {
        StockAction.Entry => "Registrar entrada",
        StockAction.Exit => "Registrar saída",
        _ => "Ajustar saldo",
    };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BalanceText), nameof(ResultText), nameof(QuantityDecimals))]
    public partial Product? Product { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Reasons), nameof(IsPurchase), nameof(ShowsPurchaseCost))]
    public partial Choice<StockMovementKind> Kind { get; set; }

    /// <summary>Fornecedores para a compra, com "Sem fornecedor" primeiro.</summary>
    public IReadOnlyList<Choice<int?>> SupplierChoices { get; }

    /// <summary>De quem a mercadoria foi comprada; vem do cadastro do produto e pode ser trocado.</summary>
    [ObservableProperty]
    public partial Choice<int?> Supplier { get; set; }

    /// <summary>Custo de cada peça nesta compra, como está na nota; serve para conferir a nota e o custo médio.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PurchaseTotalText))]
    public partial decimal? UnitCost { get; set; }

    public bool ShowsCost { get; }

    public bool IsPurchase => Kind?.Value == StockMovementKind.Purchase;

    public bool ShowsPurchaseCost => IsPurchase && ShowsCost;

    /// <summary>Total da compra pelo custo informado, para conferir com a nota.</summary>
    public string PurchaseTotalText => UnitCost is { } cost && Quantity is > 0 and var quantity
        ? $"Total desta entrada: {BrazilianFormat.Money(Money.Round(cost * quantity))}"
        : string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResultText), nameof(PurchaseTotalText))]
    public partial decimal? Quantity { get; set; }

    [ObservableProperty]
    public partial string Reason { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Notes { get; set; } = string.Empty;

    /// <summary>Número da nota fiscal da compra; só nas entradas.</summary>
    [ObservableProperty]
    public partial string Document { get; set; } = string.Empty;

    public bool IsEntry => _action == StockAction.Entry;

    public int QuantityDecimals => Product?.Family?.Unit.AllowsFractions() == true ? 3 : 0;

    public string BalanceText => Product is { } product
        ? $"{BrazilianFormat.Quantity(product.Stock)} {product.Family?.Unit.ToAbbreviation()}"
        : "—";

    /// <summary>Saldo depois do lançamento, para conferir antes de gravar.</summary>
    public string ResultText
    {
        get
        {
            if (Product is not { } product || Quantity is not { } quantity)
            {
                return "—";
            }

            return _action switch
            {
                StockAction.Entry => BrazilianFormat.Quantity(product.Stock + quantity),
                StockAction.Exit => BrazilianFormat.Quantity(product.Stock - quantity),
                _ => $"{BrazilianFormat.Quantity(quantity)} (diferença de {BrazilianFormat.SignedQuantity(quantity - product.Stock)})",
            };
        }
    }

    /// <summary>Motivos frequentes, oferecidos como sugestão.</summary>
    public IReadOnlyList<string> Reasons => Kind?.Value switch
    {
        StockMovementKind.Purchase => ["Compra de fornecedor", "Reposição", "Transferência de outra loja"],
        StockMovementKind.InitialStock => ["Contagem inicial"],
        StockMovementKind.CustomerReturn => ["Devolução de venda anterior ao sistema", "Troca"],
        StockMovementKind.Withdrawal => ["Uso interno", "Brinde", "Transferência para outra loja", "Devolução ao fornecedor"],
        StockMovementKind.Loss => ["Extravio", "Furto", "Vencimento"],
        StockMovementKind.Damage => ["Peça com defeito", "Danificado na loja"],
        _ => ["Contagem de estoque", "Correção de lançamento"],
    };

    private IReadOnlyList<StockMovementKind> Kinds { get; }

    protected override async Task<OperationResult<StockEntry>> SubmitAsync()
    {
        if (Product is not { } product)
        {
            return Operation.Failure<StockEntry>("stock.product", "Escolha qual variação movimentar.");
        }

        if (Quantity is not { } quantity)
        {
            return Operation.Failure<StockEntry>("stock.quantity.zero", "Informe a quantidade.");
        }

        var entry = new StockEntry(
            product.Id,
            Kind.Value,
            quantity,
            Reason,
            Notes,
            IsEntry ? Document : string.Empty,
            IsPurchase ? Supplier.Value : null,
            ShowsPurchaseCost ? UnitCost : null);
        var result = IsAdjustment
            ? await _stock.AdjustAsync(product.Id, quantity, Reason, Notes)
            : await _stock.RegisterAsync(entry);
        return result.Succeeded ? Operation.Success(entry) : Operation.Failure<StockEntry>(result.Issues);
    }

    protected override bool IsPresentation(string? propertyName) =>
        propertyName is nameof(IsPurchase) or nameof(ShowsPurchaseCost) or nameof(PurchaseTotalText) or nameof(BalanceText) or nameof(ResultText);

    /// <summary>A compra parte do fornecedor e do custo do cadastro do produto escolhido.</summary>
    partial void OnProductChanged(Product? value)
    {
        if (value is null)
        {
            return;
        }

        if (value.Family?.SupplierId is { } supplierId && SupplierChoices.FirstOrDefault(choice => choice.Value == supplierId) is { } known)
        {
            Supplier = known;
        }

        if (ShowsCost)
        {
            UnitCost = value.Cost;
        }
    }

    private static string Describe(StockMovementKind kind) => kind switch
    {
        StockMovementKind.Purchase => "Compra ou reposição",
        StockMovementKind.CustomerReturn => "Devolução de cliente",
        StockMovementKind.Withdrawal => "Uso, brinde ou transferência",
        _ => kind.ToDisplayName(),
    };
}
