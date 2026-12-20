using System.Windows.Input;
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

namespace StockManager.Desktop.ViewModels;

/// <summary>Venda como aparece na lista.</summary>
public sealed record SaleRow(Sale Sale)
{
    public string Number => Sale.NumberText;

    public string SoldAt => SaleText.Moment(Sale.SoldAtUtc);

    public string Customer => Sale.CustomerName;

    public string ItemCount => Sale.Items.Count == 1 ? "1 item" : $"{Sale.Items.Count} itens";

    /// <summary>O que a venda vale hoje, já sem as devoluções.</summary>
    public string Total => BrazilianFormat.Money(Sale.NetTotal);

    /// <summary>Valor original, mostrado quando devoluções ou o cancelamento o reduziram.</summary>
    public string OriginalTotal => Sale.NetTotal == Sale.Total ? string.Empty : $"de {BrazilianFormat.Money(Sale.Total)}";

    public string Methods => string.Join(", ", Sale.Payments.Select(payment => payment.Method.ToDisplayName()).Distinct());

    public string Payment => Sale.PaymentStatus.ToDisplayName();

    public BadgeTone PaymentTone => SaleText.Tone(Sale.PaymentStatus);

    public string Status => Sale.Status.ToDisplayName();

    public BadgeTone StatusTone => SaleText.Tone(Sale.Status);

    public string User => Sale.RegisteredBy;

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"Venda {Number}, {Customer}, {Total}, {Status}, {Payment}";
}

/// <summary>Vendas registradas, com filtros e os totais do que atende a eles.</summary>
public sealed partial class SalesViewModel : ListPageViewModel<SaleRow>
{
    private readonly ISaleService _sales;
    private readonly SalesCoordinator _coordinator;
    private readonly SheetExporter _sheets;

    public SalesViewModel(ISaleService sales, SalesCoordinator coordinator, SheetExporter sheets, PageServices services, TimeProvider clock)
        : base(services, new ListNoun("venda", "vendas", IsFeminine: true))
    {
        _sales = sales;
        _coordinator = coordinator;
        _sheets = sheets;
        Period = new PeriodFilter(clock, PeriodKind.Last30Days);
        Period.Changed += (_, _) => ApplyFilters();
        StatusFilter = Statuses[0];
        PaymentFilter = PaymentStatuses[0];
        MethodFilter = Methods[0];
    }

    public static IReadOnlyList<Choice<SaleStatus?>> Statuses { get; } =
    [
        new(null, "Todas as situações"),
        .. Enum.GetValues<SaleStatus>().Select(status => new Choice<SaleStatus?>(status, status.ToDisplayName())),
    ];

    public static IReadOnlyList<Choice<PaymentStatus?>> PaymentStatuses { get; } =
    [
        new(null, "Qualquer pagamento"),
        .. Enum.GetValues<PaymentStatus>().Select(status => new Choice<PaymentStatus?>(status, status.ToDisplayName())),
    ];

    public static IReadOnlyList<Choice<PaymentMethod?>> Methods { get; } =
    [
        new(null, "Todas as modalidades"),
        .. Enum.GetValues<PaymentMethod>().Select(method => new Choice<PaymentMethod?>(method, method.ToDisplayName())),
    ];

    public PeriodFilter Period { get; }

    [ObservableProperty]
    public partial Choice<SaleStatus?> StatusFilter { get; set; }

    [ObservableProperty]
    public partial Choice<PaymentStatus?> PaymentFilter { get; set; }

    [ObservableProperty]
    public partial Choice<PaymentMethod?> MethodFilter { get; set; }

    /// <summary>Valor vendido nas vendas que atendem aos filtros, em todas as páginas.</summary>
    [ObservableProperty]
    public partial string SoldText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ReceivedText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string OutstandingText { get; private set; } = string.Empty;

    protected override bool HasFilters =>
        Period.IsChanged || StatusFilter != Statuses[0] || PaymentFilter != PaymentStatuses[0] || MethodFilter != Methods[0];

    protected override IReadOnlyList<IRelayCommand> SelectionCommands => [OpenCommand, PrintReceiptCommand, ReturnItemsCommand, CancelSaleCommand];

    private bool CanChange => Selected?.Sale.Status is SaleStatus.Completed or SaleStatus.PartiallyReturned;

    public override bool HandleShortcut(Key key, ModifierKeys modifiers) =>
        key == Key.N && modifiers == ModifierKeys.Control ? Run(AddCommand) : base.HandleShortcut(key, modifiers);

    protected override object GetKey(SaleRow item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Sale.Id;
    }

    protected override async Task<PagedResult<SaleRow>> FetchAsync(PageRequest page)
    {
        var found = await _sales.SearchAsync(CreateFilter(), page);
        return new PagedResult<SaleRow>([.. found.Items.Select(sale => new SaleRow(sale))], found.TotalCount);
    }

    protected override async Task<bool> HasHiddenItemsAsync() =>
        (await _sales.SearchAsync(new SaleFilter(), new PageRequest(0, 1))).TotalCount > 0;

    protected override async Task OnLoadedAsync()
    {
        var summary = await _sales.SummarizeAsync(CreateFilter());
        SoldText = BrazilianFormat.Money(summary.Total);
        ReceivedText = BrazilianFormat.Money(summary.Received);
        OutstandingText = BrazilianFormat.Money(summary.Outstanding);
    }

    protected override void ResetFilters()
    {
        Period.Reset();
        StatusFilter = Statuses[0];
        PaymentFilter = PaymentStatuses[0];
        MethodFilter = Methods[0];
    }

    /// <summary>Grava as vendas da lista em planilha, uma linha por venda, com os filtros da tela.</summary>
    [RelayCommand]
    private async Task ExportAsync() => await _sheets.ExportAsync(new ExportRequest(ExportKind.Sales) { Sales = CreateFilter() });

    /// <summary>Grava os produtos vendidos nas vendas da lista, uma linha por item.</summary>
    [RelayCommand]
    private async Task ExportItemsAsync() => await _sheets.ExportAsync(new ExportRequest(ExportKind.SaleItems) { Sales = CreateFilter() });

    private SaleFilter CreateFilter() => new()
    {
        Text = SearchText,
        Period = Period.Range,
        Status = StatusFilter.Value,
        PaymentStatus = PaymentFilter.Value,
        Method = MethodFilter.Value,
    };

    partial void OnStatusFilterChanged(Choice<SaleStatus?> value) => ApplyFilters();

    partial void OnPaymentFilterChanged(Choice<PaymentStatus?> value) => ApplyFilters();

    partial void OnMethodFilterChanged(Choice<PaymentMethod?> value) => ApplyFilters();

    [RelayCommand]
    private void Add() => _coordinator.NewSale();

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private Task OpenAsync() => _coordinator.OpenSaleAsync(Selected!.Sale.Id);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private async Task PrintReceiptAsync() => await _coordinator.PrintReceiptAsync(Selected!.Sale.Id);

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task ReturnItemsAsync() => await _coordinator.ReturnAsync(Selected!.Sale.Id);

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task CancelSaleAsync() => await _coordinator.CancelAsync(Selected!.Sale.Id);
}
