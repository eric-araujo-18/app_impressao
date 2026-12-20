using System.Windows.Input;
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
/// Contas a pagar: compras de mercadoria a prazo e as despesas da loja, com o que vence nos próximos dias, o que está atrasado e o
/// pagamento, que pode sair do caixa. Como o resto do StockManager, é o operador quem informa o que pagou.
/// </summary>
public sealed partial class PayablesViewModel : ListPageViewModel<PayableRow>
{
    private readonly IPayableService _payables;
    private readonly ISupplierService _suppliers;
    private readonly FinanceCoordinator _coordinator;
    private PayableList _found = PayableList.Empty;

    public PayablesViewModel(IPayableService payables, ISupplierService suppliers, FinanceCoordinator coordinator, PageServices services, TimeProvider clock)
        : base(services, new ListNoun("conta", "contas", IsFeminine: true), pageSize: 100)
    {
        _payables = payables;
        _suppliers = suppliers;
        _coordinator = coordinator;
        Period = new PeriodFilter(clock, PeriodKind.All, isDue: true);
        Period.Changed += (_, _) => ApplyFilters();
        ViewFilter = Views[0];
        CategoryFilter = Categories[0];
        DateFilter = Dates[0];
        SupplierChoices = [AnySupplier];
        SupplierFilter = AnySupplier;
    }

    public static IReadOnlyList<Choice<PayableView>> Views { get; } =
    [
        new(PayableView.Open, "Em aberto"),
        new(PayableView.OnTime, "A vencer"),
        new(PayableView.Overdue, "Vencidas"),
        new(PayableView.Partial, "Pagas em parte"),
        new(PayableView.Paid, "Pagas"),
        new(PayableView.Cancelled, "Canceladas"),
        new(PayableView.All, "Todas"),
    ];

    public static IReadOnlyList<Choice<PayableCategory?>> Categories { get; } =
    [
        new(null, "Todas as categorias"),
        .. Enum.GetValues<PayableCategory>().Select(category => new Choice<PayableCategory?>(category, category.ToDisplayName())),
    ];

    /// <summary>A que data o período se refere.</summary>
    public static IReadOnlyList<Choice<PayableDate>> Dates { get; } =
    [
        new(PayableDate.Due, "Vencimento"),
        new(PayableDate.Paid, "Pagamento"),
        new(PayableDate.Created, "Lançamento"),
    ];

    private static Choice<int?> AnySupplier { get; } = new(null, "Todos os fornecedores");

    public PeriodFilter Period { get; }

    [ObservableProperty]
    public partial Choice<PayableView> ViewFilter { get; set; }

    [ObservableProperty]
    public partial Choice<PayableCategory?> CategoryFilter { get; set; }

    [ObservableProperty]
    public partial Choice<PayableDate> DateFilter { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<Choice<int?>> SupplierChoices { get; private set; }

    /// <summary>Fornecedor escolhido; nulo é qualquer um.</summary>
    [ObservableProperty]
    public partial Choice<int?>? SupplierFilter { get; set; }

    /// <summary>Soma das contas que atendem aos filtros, sem as canceladas.</summary>
    [ObservableProperty]
    public partial string AmountText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string PaidText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string OpenText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string OverdueText { get; private set; } = string.Empty;

    /// <summary>Quanto falta nas contas marcadas, para pagar de uma vez.</summary>
    public string SelectionOpenText => Selection.Count > 1 ? $"{SelectionText}: {BrazilianFormat.Money(Selection.Sum(row => row.Item.Open))} em aberto" : SelectionText;

    protected override bool HasFilters => Period.IsChanged || ViewFilter != Views[0] || CategoryFilter != Categories[0] || DateFilter != Dates[0]
        || SupplierFilter?.Value is not null;

    protected override IReadOnlyList<IRelayCommand> SelectionCommands => [PayCommand, EditCommand, ReverseCommand, CancelCommand];

    private bool CanPay => Selection.Any(row => row.Item.IsOpen);

    private bool CanEdit => Selected is { Item.IsCancelled: false };

    private bool CanReverse => Selected?.Item.Payments.Exists(payment => payment.IsActive) == true;

    private bool CanCancel => Selected is { Item: { IsCancelled: false, Paid: 0 } };

    public override bool HandleShortcut(Key key, ModifierKeys modifiers) =>
        key == Key.N && modifiers == ModifierKeys.Control ? Run(AddCommand) : base.HandleShortcut(key, modifiers);

    /// <summary>Abre a lista já filtrada, vindo da tela inicial.</summary>
    public void ShowView(PayableView view, PeriodKind period = PeriodKind.All)
    {
        ChangeFilters(() =>
        {
            SearchText = string.Empty;
            CategoryFilter = Categories[0];
            SupplierFilter = AnySupplier;
            DateFilter = Dates[0];
            Period.Choose(period);
            ViewFilter = Views.Single(option => option.Value == view);
        });
        Services.Navigation.GoTo(StorePage.Payables);
    }

    protected override object GetKey(PayableRow item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Item.Id;
    }

    protected override async Task<PagedResult<PayableRow>> FetchAsync(PageRequest page)
    {
        await LoadSuppliersAsync();
        _found = await _payables.SearchAsync(CreateFilter());
        return new PagedResult<PayableRow>(
            [.. _found.Items.Skip(page.Skip).Take(page.Size).Select(item => new PayableRow(item, _found.Today))],
            _found.Items.Count);
    }

    protected override async Task<bool> HasHiddenItemsAsync() =>
        (await _payables.SearchAsync(new PayableFilter { View = PayableView.All })).Items.Count > 0;

    protected override Task OnLoadedAsync()
    {
        AmountText = BrazilianFormat.Money(_found.Amount);
        PaidText = BrazilianFormat.Money(_found.Paid);
        OpenText = BrazilianFormat.Money(_found.Open);
        OverdueText = BrazilianFormat.Money(_found.Overdue);
        return Task.CompletedTask;
    }

    protected override void OnSelectionUpdated() => OnPropertyChanged(nameof(SelectionOpenText));

    protected override void ResetFilters()
    {
        Period.Reset();
        ViewFilter = Views[0];
        CategoryFilter = Categories[0];
        DateFilter = Dates[0];
        SupplierFilter = AnySupplier;
    }

    private PayableFilter CreateFilter() => new()
    {
        Text = SearchText,
        SupplierId = SupplierFilter?.Value,
        Category = CategoryFilter.Value,
        View = ViewFilter.Value,
        DateKind = DateFilter.Value,
        Period = Period.Range,
    };

    /// <summary>Atualiza a escolha de fornecedores sem perder o que estava escolhido.</summary>
    private async Task LoadSuppliersAsync()
    {
        var active = await _suppliers.GetActiveAsync();
        List<Choice<int?>> choices = [AnySupplier, .. active.Select(supplier => new Choice<int?>(supplier.Id, supplier.Name))];

        // Um fornecedor desativado continua escolhido até o usuário trocar.
        if (SupplierFilter is { Value: { } id } chosen && !choices.Exists(choice => choice.Value == id))
        {
            choices.Add(chosen);
        }

        if (!choices.SequenceEqual(SupplierChoices))
        {
            var chosenId = SupplierFilter?.Value;
            SupplierChoices = choices;
            SupplierFilter = choices.Find(choice => choice.Value == chosenId) ?? AnySupplier;
        }
    }

    partial void OnViewFilterChanged(Choice<PayableView> value) => ApplyFilters();

    partial void OnCategoryFilterChanged(Choice<PayableCategory?> value) => ApplyFilters();

    partial void OnDateFilterChanged(Choice<PayableDate> value) => ApplyFilters();

    partial void OnSupplierFilterChanged(Choice<int?>? value) => ApplyFilters();

    [RelayCommand]
    private async Task AddAsync() => await _coordinator.AddPayableAsync();

    [RelayCommand(CanExecute = nameof(CanPay))]
    private async Task PayAsync() => await _coordinator.PayAsync([.. Selection.Select(row => row.Item)]);

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task EditAsync() => await _coordinator.EditPayableAsync(Selected!.Item);

    [RelayCommand(CanExecute = nameof(CanReverse))]
    private async Task ReverseAsync() => await _coordinator.ReversePaymentAsync(Selected!.Item);

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private async Task CancelAsync() => await _coordinator.CancelPayableAsync(Selected!.Item);

    /// <summary>Grava as contas da lista, com os filtros da tela.</summary>
    [RelayCommand]
    private async Task ExportAsync() => await _coordinator.ExportAsync(new ExportRequest(ExportKind.Payables) { Payables = CreateFilter() });

    /// <summary>Grava os pagamentos feitos no período escolhido, com o fornecedor, a categoria e a pesquisa da tela.</summary>
    [RelayCommand]
    private async Task ExportPaymentsAsync() => await _coordinator.ExportAsync(new ExportRequest(ExportKind.PayablePayments)
    {
        Payables = CreateFilter() with { DateKind = PayableDate.Paid },
        Period = Period.Range,
    });
}
