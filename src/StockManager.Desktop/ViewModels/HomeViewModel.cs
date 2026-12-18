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

/// <summary>Tela inicial: como está o estoque e, para quem pode ver relatórios, como vão as vendas do dia e do mês.</summary>
public sealed partial class HomeViewModel(
    IReportService reports,
    ISettingsService settings,
    StockViewModel stock,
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
        Dashboard = await reports.GetDashboardAsync();
    }

    protected override bool ReloadsForEachUser => true;

    /// <summary>Quem entra depois não vê, nem por um instante, os valores de quem saiu.</summary>
    public override void Abandon() => Dashboard = null;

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

    [RelayCommand]
    private void NewSale() => sales.NewSale();

    [RelayCommand]
    private void OpenReports() => Services.Navigation.GoTo(StorePage.Reports);

    [RelayCommand]
    private void OpenSales() => Services.Navigation.GoTo(StorePage.Sales);
}
