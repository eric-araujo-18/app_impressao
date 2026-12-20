using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;
using StockManager.Desktop.Services;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Cadastro de fornecedor. Só o nome é obrigatório: o resto a loja preenche quando precisar.</summary>
public sealed partial class SupplierDialogViewModel : EditorDialogViewModel<Supplier>
{
    private readonly Supplier _original;
    private readonly ISupplierService _suppliers;

    public SupplierDialogViewModel(Supplier supplier, ISupplierService suppliers, DialogService dialogs)
        : base(dialogs)
    {
        ArgumentNullException.ThrowIfNull(supplier);
        _original = supplier;
        _suppliers = suppliers;
        Name = supplier.Name;
        CompanyName = supplier.CompanyName;
        Document = TaxDocument.Format(supplier.Document);
        ContactName = supplier.ContactName;
        Phone = BrazilianFormat.Phone(supplier.Phone);
        WhatsApp = BrazilianFormat.Phone(supplier.WhatsApp);
        Email = supplier.Email;
        Address = supplier.Address;
        City = supplier.City;
        State = supplier.State;
        PaymentTerms = supplier.PaymentTerms;
        LeadTimeDays = supplier.LeadTimeDays;
        Notes = supplier.Notes;
        IsActive = supplier.IsActive;
        TrackChanges();
    }

    public override string Title => IsNew ? "Novo fornecedor" : _original.Name;

    public override double Width => 780;

    public static IReadOnlyList<string> States => CustomerValidator.States;

    /// <summary>Sugestões para as condições de pagamento; o campo aceita qualquer texto.</summary>
    public static IReadOnlyList<string> TermSuggestions { get; } =
        ["À vista", "Boleto 28 dias", "30 dias", "30/60 dias", "30/60/90 dias", "Pix na entrega", "Consignado"];

    public bool IsNew => _original.Id == 0;

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial string CompanyName { get; set; }

    [ObservableProperty]
    public partial string Document { get; set; }

    [ObservableProperty]
    public partial string ContactName { get; set; }

    [ObservableProperty]
    public partial string Phone { get; set; }

    [ObservableProperty]
    public partial string WhatsApp { get; set; }

    [ObservableProperty]
    public partial string Email { get; set; }

    [ObservableProperty]
    public partial string Address { get; set; }

    [ObservableProperty]
    public partial string City { get; set; }

    [ObservableProperty]
    public partial string State { get; set; }

    [ObservableProperty]
    public partial string PaymentTerms { get; set; }

    [ObservableProperty]
    public partial decimal? LeadTimeDays { get; set; }

    [ObservableProperty]
    public partial string Notes { get; set; }

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    protected override Task<OperationResult<Supplier>> SubmitAsync()
    {
        if (LeadTimeDays is { } days && (days != decimal.Truncate(days) || days < 0 || days > Supplier.MaxLeadTimeDays))
        {
            return Task.FromResult(Operation.Failure<Supplier>(
                "supplier.lead.range", $"O prazo de entrega vai de 0 a {Supplier.MaxLeadTimeDays} dias, sem frações."));
        }

        var supplier = _original.Clone();
        supplier.Name = Name;
        supplier.CompanyName = CompanyName;
        supplier.Document = Document;
        supplier.ContactName = ContactName;
        supplier.Phone = Phone;
        supplier.WhatsApp = WhatsApp;
        supplier.Email = Email;
        supplier.Address = Address;
        supplier.City = City;
        supplier.State = State;
        supplier.PaymentTerms = PaymentTerms;
        supplier.LeadTimeDays = LeadTimeDays is { } lead ? (int)lead : null;
        supplier.Notes = Notes;
        supplier.IsActive = IsNew || IsActive;
        return _suppliers.SaveAsync(supplier);
    }
}

/// <summary>Variação de um fornecedor, como aparece na ficha dele.</summary>
public sealed record SupplierProductRow(Product Product)
{
    public string Code => Product.Code;

    public string Name => Product.Family?.Name ?? string.Empty;

    public string Variation => string.Join(" · ", new[] { Product.Size, Product.Color }.Where(part => part.Length > 0));

    public string Stock => SaleText.Quantity(Product.Stock, Product.Family?.Unit ?? MeasureUnit.Unit);

    public string Cost => BrazilianFormat.Money(Product.Cost);

    public override string ToString() => Variation.Length > 0 ? $"{Code} {Name} {Variation}" : $"{Code} {Name}";
}

/// <summary>Entrada de mercadoria do fornecedor, como aparece na ficha.</summary>
public sealed record SupplierPurchaseRow(StockMovement Movement, bool ShowsCost)
{
    public string Date => SaleText.Day(Movement.OccurredAtUtc);

    public string Product => Movement.Product is { } product
        ? string.Join(" · ", new[] { product.Name, product.Size, product.Color }.Where(part => part.Length > 0))
        : string.Empty;

    public string Quantity => Movement.Quantity.ToString("N0", CultureInfo.CurrentCulture);

    public string Document => Movement.Document.Length > 0 ? $"NF {Movement.Document}" : string.Empty;

    public string Cost => ShowsCost && Movement.UnitCost is { } cost ? $"{BrazilianFormat.Money(cost)} cada" : string.Empty;

    public string Total => ShowsCost && Movement.UnitCost is { } cost ? BrazilianFormat.Money(Money.Round(cost * Movement.Quantity)) : string.Empty;

    public override string ToString() => $"{Date}, {Product}, {Quantity}";
}

/// <summary>Ficha do fornecedor: contato, condições, produtos, compras e contas do período, em uma tela só.</summary>
public sealed partial class SupplierFileDialogViewModel : DialogViewModel<bool>
{
    private readonly ISupplierService _suppliers;
    private readonly FinanceCoordinator _coordinator;
    private readonly AccessControl _access;
    private readonly TimeProvider _clock;
    private SupplierFile? _file;

    public SupplierFileDialogViewModel(
        Supplier supplier, ISupplierService suppliers, FinanceCoordinator coordinator, AccessControl access, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(supplier);
        Supplier = supplier;
        _suppliers = suppliers;
        _coordinator = coordinator;
        _access = access;
        _clock = clock;
        Period = new PeriodFilter(clock, PeriodKind.ThisYear);
        Period.Changed += async (_, _) => await LoadAsync();
    }

    public override string Title => Supplier.Name;

    public override double Width => 1040;

    public override bool IsTall => true;

    [ObservableProperty]
    public partial Supplier Supplier { get; private set; }

    /// <summary>Período das compras e das contas mostradas.</summary>
    public PeriodFilter Period { get; }

    public string CompanyName => Supplier.CompanyName;

    public string Document => TaxDocument.Format(Supplier.Document);

    public string DocumentLabel => Supplier.Document.Length == 11 ? "CPF" : "CNPJ";

    public string Contact => Supplier.ContactName;

    public string Phone => BrazilianFormat.Phone(Supplier.Phone);

    public string WhatsApp => BrazilianFormat.Phone(Supplier.WhatsApp);

    public string Email => Supplier.Email;

    public string Address => string.Join(" · ", new[] { Supplier.Address, Supplier.Place }.Where(part => part.Length > 0));

    public string PaymentTerms => Supplier.PaymentTerms;

    public string LeadTime => Supplier.LeadTimeDays switch
    {
        null => string.Empty,
        0 => "Entrega no mesmo dia",
        1 => "1 dia",
        var days => $"{days} dias",
    };

    public string Notes => Supplier.Notes;

    public string Situation => Supplier.IsActive ? string.Empty : "Fornecedor desativado: não aparece nas escolhas, mas o histórico continua aqui.";

    /// <summary>As contas só aparecem para quem cuida delas.</summary>
    public bool ShowsPayables => _access.Has(AccessRight.ManagePayables);

    public ObservableCollection<SupplierProductRow> Products { get; } = [];

    public ObservableCollection<SupplierPurchaseRow> Purchases { get; } = [];

    public ObservableCollection<PayableRow> Payables { get; } = [];

    [ObservableProperty]
    public partial string ProductsText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string PurchasedText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string PurchasedDetail { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string OpenText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string OverdueText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasNoProducts { get; private set; }

    [ObservableProperty]
    public partial bool HasNoPurchases { get; private set; }

    [ObservableProperty]
    public partial bool HasNoPayables { get; private set; }

    /// <summary>Lê os produtos, as compras e as contas do período.</summary>
    public async Task LoadAsync()
    {
        _file = await _suppliers.GetFileAsync(Supplier.Id, Period.Range);
        if (_file is null)
        {
            return;
        }

        var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
        var showsCost = _access.Has(AccessRight.ViewCosts);
        Replace(Products, _file.Products.Select(product => new SupplierProductRow(product)));
        Replace(Purchases, _file.Purchases.Select(movement => new SupplierPurchaseRow(movement, showsCost)));
        Replace(Payables, ShowsPayables ? _file.Payables.Select(payable => new PayableRow(payable, today)) : []);
        ProductsText = _file.Products.Count == 1 ? "1 produto" : $"{_file.Products.Count:N0} produtos";
        PurchasedText = showsCost ? BrazilianFormat.Money(_file.PurchasedAmount) : $"{_file.PurchasedQuantity:N0} un.";
        PurchasedDetail = _file.Purchases.Count switch
        {
            0 => "Nenhuma entrada no período",
            1 => showsCost ? $"1 entrada, {_file.PurchasedQuantity:N0} un." : "1 entrada",
            var count => showsCost ? $"{count} entradas, {_file.PurchasedQuantity:N0} un." : $"{count} entradas",
        };
        OpenText = BrazilianFormat.Money(_file.Open);
        var overdue = _file.Payables.Where(payable => payable.IsOverdue(today)).ToList();
        OverdueText = overdue.Count switch
        {
            0 => string.Empty,
            1 => $"1 conta vencida, {BrazilianFormat.Money(overdue.Sum(payable => payable.Open))}",
            var count => $"{count} contas vencidas, {BrazilianFormat.Money(overdue.Sum(payable => payable.Open))}",
        };
        HasNoProducts = Products.Count == 0;
        HasNoPurchases = Purchases.Count == 0;
        HasNoPayables = Payables.Count == 0;
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }

    [RelayCommand]
    private async Task EditAsync()
    {
        if (await _coordinator.EditSupplierAsync(Supplier.Id) is { } edited)
        {
            Supplier = edited;
            OnPropertyChanged(string.Empty);
            await LoadAsync();
        }
    }

    [RelayCommand]
    private async Task AddPayableAsync()
    {
        if (await _coordinator.AddPayableAsync(Supplier) is not null)
        {
            await LoadAsync();
        }
    }

    [RelayCommand]
    private async Task PayAsync()
    {
        var open = _file?.Payables.Where(payable => payable.IsOpen).ToList() ?? [];
        if (open.Count == 0)
        {
            return;
        }

        if (await _coordinator.PayAsync(open) is not null)
        {
            await LoadAsync();
        }
    }

    [RelayCommand]
    private async Task ExportPurchasesAsync() => await _coordinator.ExportAsync(new ExportRequest(ExportKind.Purchases)
    {
        Movements = new MovementFilter { Kind = StockMovementKind.Purchase, SupplierId = Supplier.Id, Period = Period.Range },
        FileName = $"Compras de {SafeName} {Today:yyyy-MM-dd}",
    });

    [RelayCommand]
    private async Task ExportPayablesAsync() => await _coordinator.ExportAsync(new ExportRequest(ExportKind.Payables)
    {
        Payables = new PayableFilter { SupplierId = Supplier.Id, View = PayableView.All, Period = Period.Range },
        FileName = $"Contas de {SafeName} {Today:yyyy-MM-dd}",
    });

    [RelayCommand]
    private void Done() => Close(true);

    private DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    /// <summary>Nome do fornecedor sem os caracteres que o Windows não aceita em nomes de arquivo.</summary>
    private string SafeName => string.Concat(Supplier.Name.Select(character => Path.GetInvalidFileNameChars().Contains(character) ? '-' : character)).Trim();
}
