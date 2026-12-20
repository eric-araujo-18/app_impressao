using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Reports;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.Services;

namespace StockManager.Desktop.ViewModels;

/// <summary>Produto na lista dos mais vendidos do mês.</summary>
public sealed record TopSellerRow(int Position, TopSeller Seller)
{
    public string Name => Seller.Name;

    public string Quantity => SaleText.Quantity(Seller.Quantity, Seller.Unit);

    public string Total => BrazilianFormat.Money(Seller.Total);

    public override string ToString() => $"{Position}º, {Name}: {Quantity}, {Total}";
}

/// <summary>Parcelas vencidas e as que vencem nos próximos dias, para a tela inicial.</summary>
public sealed record HomeReceivables(ReceivableList Overdue, ReceivableList DueSoon);

/// <summary>Tela inicial: como está o estoque e, para quem pode ver relatórios, como vão as vendas do dia e do mês.</summary>
public sealed partial class HomeViewModel(
    IReportService reports,
    ISettingsService settings,
    IReceivableService receivables,
    IPayableService payables,
    ICashService cash,
    StockViewModel stock,
    ReceivablesViewModel receivablesPage,
    PayablesViewModel payablesPage,
    SalesCoordinator sales,
    TimeProvider clock,
    PageServices services) : StorePageViewModel(services)
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProductsText))]
    [NotifyPropertyChangedFor(nameof(VariationsText))]
    [NotifyPropertyChangedFor(nameof(LowStockText))]
    [NotifyPropertyChangedFor(nameof(OutOfStockText))]
    [NotifyPropertyChangedFor(nameof(CustomersText))]
    [NotifyPropertyChangedFor(nameof(ShowsSales))]
    [NotifyPropertyChangedFor(nameof(TodayText))]
    [NotifyPropertyChangedFor(nameof(TodayCountText))]
    [NotifyPropertyChangedFor(nameof(MonthText))]
    [NotifyPropertyChangedFor(nameof(MonthCountText))]
    [NotifyPropertyChangedFor(nameof(DiscountsText))]
    [NotifyPropertyChangedFor(nameof(OutstandingText))]
    [NotifyPropertyChangedFor(nameof(PendingText))]
    [NotifyPropertyChangedFor(nameof(TopSellers))]
    [NotifyPropertyChangedFor(nameof(HasTopSellers))]
    [NotifyCanExecuteChangedFor(nameof(ShowLowStockCommand))]
    [NotifyCanExecuteChangedFor(nameof(ShowOutOfStockCommand))]
    public partial StoreDashboard? Dashboard { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOverdue))]
    [NotifyPropertyChangedFor(nameof(HasDueSoon))]
    [NotifyPropertyChangedFor(nameof(OverdueText))]
    [NotifyPropertyChangedFor(nameof(OverdueCountText))]
    [NotifyPropertyChangedFor(nameof(DueSoonText))]
    [NotifyPropertyChangedFor(nameof(DueSoonCountText))]
    [NotifyCanExecuteChangedFor(nameof(ShowOverdueCommand))]
    [NotifyCanExecuteChangedFor(nameof(ShowDueSoonCommand))]
    public partial HomeReceivables? Receivables { get; private set; }

    /// <summary>Contas a pagar vencidas e as que vencem nos próximos dias; nulo para quem não cuida delas.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOverduePayables))]
    [NotifyPropertyChangedFor(nameof(PayablesText))]
    [NotifyPropertyChangedFor(nameof(PayablesDetailText))]
    public partial PayableSummary? Payables { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CashStatusText))]
    [NotifyPropertyChangedFor(nameof(CashDetailText))]
    [NotifyPropertyChangedFor(nameof(CashExpectedText))]
    [NotifyPropertyChangedFor(nameof(IsCashOpen))]
    [NotifyPropertyChangedFor(nameof(CashActionText))]
    public partial CashState? Cash { get; private set; }

    [ObservableProperty]
    public partial string Greeting { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string DateText { get; private set; } = string.Empty;

    public string ProductsText => Count(Dashboard?.Products, "produto", "produtos");

    public string VariationsText => Dashboard is { Variations: var count }
        ? count == 1 ? "1 item à venda, contando tamanhos e cores" : $"{count:N0} itens à venda, contando tamanhos e cores"
        : string.Empty;

    public string LowStockText => Count(Dashboard?.LowStock, "item", "itens");

    public string OutOfStockText => Count(Dashboard?.OutOfStock, "item", "itens");

    public string CustomersText => Count(Dashboard?.Customers, "cliente", "clientes");

    /// <summary>Os valores de vendas aparecem só para quem pode ver relatórios.</summary>
    public bool ShowsSales => Dashboard?.Sales is not null;

    public string TodayText => BrazilianFormat.Money(Dashboard?.Sales?.Today.Total ?? 0);

    public string TodayCountText => Count(Dashboard?.Sales?.Today.Count, "venda", "vendas");

    public string MonthText => BrazilianFormat.Money(Dashboard?.Sales?.Month.Total ?? 0);

    public string MonthCountText => Count(Dashboard?.Sales?.Month.Count, "venda", "vendas");

    public string DiscountsText => BrazilianFormat.Money(Dashboard?.Sales?.MonthDiscounts ?? 0);

    public string OutstandingText => BrazilianFormat.Money(Dashboard?.Sales?.Outstanding ?? 0);

    public string PendingText => Dashboard?.Sales?.PendingSales switch
    {
        null or 0 => "Nenhuma venda com valor a receber",
        1 => "Em 1 venda",
        var count => $"Em {count:N0} vendas",
    };

    public IReadOnlyList<TopSellerRow> TopSellers =>
        [.. (Dashboard?.Sales?.TopSellers ?? []).Select((seller, index) => new TopSellerRow(index + 1, seller))];

    public bool HasTopSellers => TopSellers.Count > 0;

    public bool HasOverdue => Receivables?.Overdue.Items.Count > 0;

    public bool HasDueSoon => Receivables?.DueSoon.Items.Count > 0;

    public string OverdueText => BrazilianFormat.Money(Receivables?.Overdue.Open ?? 0);

    public string OverdueCountText => Receivables?.Overdue.Items.Count switch
    {
        null => string.Empty,
        0 => "Nenhuma parcela vencida",
        1 => "1 parcela vencida",
        var count => $"{count:N0} parcelas vencidas",
    };

    public string DueSoonText => BrazilianFormat.Money(Receivables?.DueSoon.Open ?? 0);

    public string DueSoonCountText => Receivables?.DueSoon.Items.Count switch
    {
        null => string.Empty,
        0 => "Nada vence nos próximos 7 dias",
        1 => "1 parcela nos próximos 7 dias",
        var count => $"{count:N0} parcelas nos próximos 7 dias",
    };

    public bool HasOverduePayables => Payables is { OverdueCount: > 0 };

    /// <summary>O que está vencido; sem atraso, o que vence nos próximos dias.</summary>
    public string PayablesText => Payables switch
    {
        null => string.Empty,
        { OverdueCount: > 0 } summary => BrazilianFormat.Money(summary.Overdue),
        var summary => BrazilianFormat.Money(summary.DueSoon),
    };

    public string PayablesDetailText => Payables switch
    {
        null => string.Empty,
        { OverdueCount: > 0 } summary => (summary.OverdueCount == 1 ? "1 conta vencida" : $"{summary.OverdueCount:N0} contas vencidas")
            + (summary.DueSoonCount > 0 ? $"; {BrazilianFormat.Money(summary.DueSoon)} vencem em {PayableSummary.DueSoonDays} dias" : string.Empty),
        { DueSoonCount: 0 } => $"Nada vence nos próximos {PayableSummary.DueSoonDays} dias",
        { DueSoonCount: 1 } => $"1 conta vence nos próximos {PayableSummary.DueSoonDays} dias",
        var summary => $"{summary.DueSoonCount:N0} contas vencem nos próximos {PayableSummary.DueSoonDays} dias",
    };

    public bool IsCashOpen => Cash?.IsOpen == true;

    public string CashStatusText => Cash switch
    {
        null => string.Empty,
        { IsOpen: true } => "Aberto",
        _ => "Fechado",
    };

    public string CashDetailText => Cash switch
    {
        { Open: { } open } => $"Caixa {open.NumberText}, desde {SaleText.Moment(open.OpenedAtUtc)}, por {open.OpenedBy}",
        { LastClosed: { ClosedAtUtc: { } closed } } => $"Último fechamento em {SaleText.Moment(closed)}",
        { } => "O caixa ainda não foi aberto nenhuma vez",
        null => string.Empty,
    };

    public string CashExpectedText => Cash?.Summary is { } summary ? $"{BrazilianFormat.Money(summary.Expected)} na gaveta" : string.Empty;

    public string CashActionText => IsCashOpen ? "Ver o caixa" : "Abrir o caixa";

    public bool ShowsFinance => CanSell || CanOperateCash || CanManagePayables;

    public bool CanManagePayables => Services.Access.UserHas(AccessRight.ManagePayables);

    public bool CanOperateCash => Services.Access.UserHas(AccessRight.OperateCashRegister);

    public bool CanSell => Services.Access.UserHas(AccessRight.RegisterSales);

    public bool CanSeeReports => Services.Access.UserHas(AccessRight.ViewReports);

    protected override async Task LoadAsync()
    {
        var now = clock.GetLocalNow().DateTime;
        var name = Services.Access.User?.Name;
        var salute = now.Hour switch
        {
            < 5 => "Boa noite",
            < 12 => "Bom dia",
            < 18 => "Boa tarde",
            _ => "Boa noite",
        };
        Greeting = name is null ? salute : $"{salute}, {name.Split(' ')[0]}";
        var store = StoreProfile.From(settings.Current);
        var day = now.ToString("dddd, d 'de' MMMM 'de' yyyy", MeasurementText.Culture);
        DateText = string.Join(" · ", new[] { store.TradeName.Length > 0 ? store.TradeName : store.Name, day }.Where(part => part.Length > 0));
        OnPropertyChanged(nameof(CanSell));
        OnPropertyChanged(nameof(CanSeeReports));
        OnPropertyChanged(nameof(CanOperateCash));
        OnPropertyChanged(nameof(CanManagePayables));
        OnPropertyChanged(nameof(ShowsFinance));
        Dashboard = await reports.GetDashboardAsync();
        var today = DateOnly.FromDateTime(now);
        // Os próximos 7 dias contam hoje, como o filtro "Próximos 7 dias" que o botão "Ver parcelas" abre.
        Receivables = new HomeReceivables(
            await receivables.SearchAsync(new ReceivableFilter { View = ReceivableView.Overdue }),
            await receivables.SearchAsync(new ReceivableFilter { View = ReceivableView.OnTime, Due = new DateRange(today, today.AddDays(6)) }));
        Cash = CanOperateCash ? await cash.GetStateAsync() : null;
        Payables = CanManagePayables ? await payables.SummarizeAsync() : null;
    }

    protected override bool ReloadsForEachUser => true;

    /// <summary>Quem entra depois não vê, nem por um instante, os valores de quem saiu.</summary>
    public override void Abandon()
    {
        Dashboard = null;
        Receivables = null;
        Cash = null;
        Payables = null;
    }

    private static string Count(int? count, string singular, string plural) => count switch
    {
        null => string.Empty,
        1 => $"1 {singular}",
        var value => $"{value:N0} {plural}",
    };

    private bool HasLowStock() => Dashboard is { LowStock: > 0 };

    private bool HasOutOfStock() => Dashboard is { OutOfStock: > 0 };


    [RelayCommand(CanExecute = nameof(HasLowStock))]
    private void ShowLowStock() => stock.ShowLevel(StockLevel.Low);

    [RelayCommand(CanExecute = nameof(HasOutOfStock))]
    private void ShowOutOfStock() => stock.ShowLevel(StockLevel.Out);

    [RelayCommand(CanExecute = nameof(HasOverdue))]
    private void ShowOverdue() => receivablesPage.ShowView(ReceivableView.Overdue);

    [RelayCommand(CanExecute = nameof(HasDueSoon))]
    private void ShowDueSoon() => receivablesPage.ShowView(ReceivableView.OnTime, PeriodKind.Next7Days);

    /// <summary>Abre as contas vencidas; sem atraso, as que vencem nos próximos dias.</summary>
    [RelayCommand]
    private void ShowPayables()
    {
        if (HasOverduePayables)
        {
            payablesPage.ShowView(PayableView.Overdue);
        }
        else
        {
            payablesPage.ShowView(PayableView.Open, PeriodKind.Next7Days);
        }
    }

    [RelayCommand]
    private void OpenCash() => Services.Navigation.GoTo(StorePage.Cash);

    [RelayCommand]
    private void NewSale() => sales.NewSale();

    [RelayCommand]
    private void OpenReports() => Services.Navigation.GoTo(StorePage.Reports);

    [RelayCommand]
    private void OpenSales() => Services.Navigation.GoTo(StorePage.Sales);
}
