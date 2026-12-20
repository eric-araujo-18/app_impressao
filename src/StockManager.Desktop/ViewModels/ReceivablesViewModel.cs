using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.Services;
using StockManager.Desktop.ViewModels.Dialogs;

namespace StockManager.Desktop.ViewModels;

/// <summary>
/// Contas a receber: parcelas do carnê, fiado, boletos e cheques, com os totais e o recebimento no balcão. Como o resto do StockManager,
/// é o operador quem informa o que recebeu.
/// </summary>
public sealed partial class ReceivablesViewModel : ListPageViewModel<ReceivableRow>
{
    private readonly IReceivableService _receivables;
    private readonly SalesCoordinator _coordinator;
    private readonly TimeProvider _clock;
    private readonly SheetExporter _sheets;
    private ReceivableList _found = ReceivableList.Empty;

    public ReceivablesViewModel(
        IReceivableService receivables, SalesCoordinator coordinator, SheetExporter sheets, PageServices services, TimeProvider clock)
        : base(services, new ListNoun("parcela", "parcelas", IsFeminine: true), pageSize: 100)
    {
        _receivables = receivables;
        _coordinator = coordinator;
        _sheets = sheets;
        _clock = clock;
        Due = new PeriodFilter(clock, PeriodKind.All, isDue: true);
        Due.Changed += (_, _) => ApplyFilters();
        ViewFilter = Views[0];
        MethodFilter = Methods[0];
    }

    public static IReadOnlyList<Choice<ReceivableView>> Views { get; } =
    [
        new(ReceivableView.Open, "Em aberto"),
        new(ReceivableView.OnTime, "No prazo"),
        new(ReceivableView.Overdue, "Vencidas"),
        new(ReceivableView.Partial, "Pagas em parte"),
        new(ReceivableView.Received, "Recebidas"),
        new(ReceivableView.All, "Todas"),
    ];

    /// <summary>As formas a prazo primeiro, como no sistema antigo da loja.</summary>
    public static IReadOnlyList<Choice<PaymentMethod?>> Methods { get; } =
    [
        new(null, "Todas as formas"),
        .. Enum.GetValues<PaymentMethod>()
            .OrderBy(method => method.IsDeferred() ? 0 : 1)
            .ThenBy(method => method switch
            {
                PaymentMethod.Carne => 0,
                PaymentMethod.StoreTab => 1,
                PaymentMethod.BankSlip => 2,
                PaymentMethod.Cheque => 3,
                _ => 4 + (int)method,
            })
            .Select(method => new Choice<PaymentMethod?>(method, method.ToDisplayName())),
    ];

    /// <summary>Período de vencimento.</summary>
    public PeriodFilter Due { get; }

    [ObservableProperty]
    public partial Choice<ReceivableView> ViewFilter { get; set; }

    [ObservableProperty]
    public partial Choice<PaymentMethod?> MethodFilter { get; set; }

    /// <summary>Soma das parcelas que atendem aos filtros, já descontadas as devoluções.</summary>
    [ObservableProperty]
    public partial string AmountText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ReceivedText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string OpenText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string OverdueText { get; private set; } = string.Empty;

    /// <summary>Quanto falta nas parcelas marcadas, para receber de uma vez.</summary>
    public string SelectionOpenText => Selection.Count > 1 ? $"{SelectionText}: {BrazilianFormat.Money(Selection.Sum(row => row.Item.Open))} em aberto" : SelectionText;

    protected override bool HasFilters => Due.IsChanged || ViewFilter != Views[0] || MethodFilter != Methods[0];

    protected override IReadOnlyList<IRelayCommand> SelectionCommands =>
        [ReceiveCommand, ReverseCommand, PrintCarneCommand, PrintReceiptCommand, OpenSaleCommand];

    private bool CanReceive => Selection.Any(row => row.Item.IsOpen);

    private bool CanReverse => Selected?.Item.Payment.Receipts.Exists(receipt => receipt.IsActive) == true;

    private bool CanPrintCarne => Selected?.Item.Payment.IsInstallment == true;

    /// <summary>Abre a lista já filtrada, vindo da tela inicial.</summary>
    public void ShowView(ReceivableView view, PeriodKind due = PeriodKind.All)
    {
        ChangeFilters(() =>
        {
            SearchText = string.Empty;
            Due.Choose(due);
            MethodFilter = Methods[0];
            ViewFilter = Views.Single(option => option.Value == view);
        });
        Services.Navigation.GoTo(StorePage.Receivables);
    }

    protected override object GetKey(ReceivableRow item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Item.Payment.Id;
    }

    protected override async Task<PagedResult<ReceivableRow>> FetchAsync(PageRequest page)
    {
        _found = await _receivables.SearchAsync(CreateFilter());
        var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
        return new PagedResult<ReceivableRow>(
            [.. _found.Items.Skip(page.Skip).Take(page.Size).Select(item => new ReceivableRow(item, today))],
            _found.Items.Count);
    }

    protected override async Task<bool> HasHiddenItemsAsync() =>
        (await _receivables.SearchAsync(new ReceivableFilter { View = ReceivableView.All })).Items.Count > 0;

    protected override Task OnLoadedAsync()
    {
        AmountText = BrazilianFormat.Money(_found.Amount);
        ReceivedText = BrazilianFormat.Money(_found.Received);
        OpenText = BrazilianFormat.Money(_found.Open);
        OverdueText = BrazilianFormat.Money(_found.Overdue);
        return Task.CompletedTask;
    }

    protected override void OnSelectionUpdated() => OnPropertyChanged(nameof(SelectionOpenText));

    protected override void ResetFilters()
    {
        Due.Reset();
        ViewFilter = Views[0];
        MethodFilter = Methods[0];
    }

    private ReceivableFilter CreateFilter() => new()
    {
        Text = SearchText,
        View = ViewFilter.Value,
        Method = MethodFilter.Value,
        Due = Due.Range,
    };

    partial void OnViewFilterChanged(Choice<ReceivableView> value) => ApplyFilters();

    partial void OnMethodFilterChanged(Choice<PaymentMethod?> value) => ApplyFilters();

    [RelayCommand(CanExecute = nameof(CanReceive))]
    private async Task ReceiveAsync() => await _coordinator.ReceiveAsync([.. Selection.Select(row => row.Item)]);

    [RelayCommand(CanExecute = nameof(CanReverse))]
    private async Task ReverseAsync() => await _coordinator.ReverseAsync(Selected!.Item);

    [RelayCommand(CanExecute = nameof(CanPrintCarne))]
    private async Task PrintCarneAsync() => await _coordinator.PrintCarneAsync(Selected!.Item.Sale.Id);

    [RelayCommand(CanExecute = nameof(CanReverse))]
    private async Task PrintReceiptAsync() => await _coordinator.PrintPaymentReceiptAsync(Selected!.Item);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private Task OpenSaleAsync() => _coordinator.OpenSaleAsync(Selected!.Item.Sale.Id);

    /// <summary>Grava as parcelas da lista em planilha, com o que foi pago e o que falta, e os filtros da tela.</summary>
    [RelayCommand]
    private async Task ExportAsync() => await _sheets.ExportAsync(new ExportRequest(ExportKind.Receivables) { Receivables = CreateFilter() });
}
