using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.Services;

namespace StockManager.Desktop.ViewModels;

/// <summary>Fornecedor como aparece na lista.</summary>
/// <param name="Summary">Cadastro e números do fornecedor.</param>
/// <param name="ShowsDebts">Falso para quem não cuida das contas a pagar: o que se deve fica escondido.</param>
public sealed record SupplierRow(SupplierSummary Summary, bool ShowsDebts)
{
    public string Name => Summary.Supplier.Name;

    /// <summary>Razão social e CNPJ, abaixo do nome.</summary>
    public string Detail => string.Join(" · ", new[] { Summary.Supplier.CompanyName, TaxDocument.Format(Summary.Supplier.Document) }
        .Where(part => part.Length > 0));

    public string Contact => Summary.Supplier.ContactName;

    /// <summary>Telefone, ou o WhatsApp quando só ele foi informado.</summary>
    public string Phone => BrazilianFormat.Phone(Summary.Supplier.Phone.Length > 0 ? Summary.Supplier.Phone : Summary.Supplier.WhatsApp);

    public string City => Summary.Supplier.Place;

    public string Terms => Summary.Supplier.PaymentTerms;

    public string LeadTime => Summary.Supplier.LeadTimeDays is { } days ? (days == 1 ? "1 dia" : $"{days} dias") : string.Empty;

    public string Products => Summary.ProductCount.ToString("N0", MeasurementText.Culture);

    public string LastPurchase => Summary.LastPurchaseUtc is { } last ? SaleText.Day(last) : "—";

    public string Open => !ShowsDebts ? string.Empty : Summary.Open > 0 ? BrazilianFormat.Money(Summary.Open) : "—";

    public string Overdue => ShowsDebts && Summary.Overdue > 0 ? $"{BrazilianFormat.Money(Summary.Overdue)} vencido" : string.Empty;

    public string Status => Summary.Supplier.IsActive ? string.Empty : "Inativo";

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => Detail.Length > 0 ? $"{Name}, {Detail}" : Name;
}

/// <summary>
/// Cadastro de fornecedores: quem vende para a loja, como falar com ele, as condições combinadas e o prazo de entrega. A ficha reúne os
/// produtos, as compras e as contas de cada um.
/// </summary>
public sealed partial class SuppliersViewModel : ListPageViewModel<SupplierRow>
{
    private readonly ISupplierService _suppliers;
    private readonly FinanceCoordinator _coordinator;

    public SuppliersViewModel(ISupplierService suppliers, FinanceCoordinator coordinator, PageServices services, TimeProvider clock)
        : base(services, new ListNoun("fornecedor", "fornecedores"))
    {
        _suppliers = suppliers;
        _coordinator = coordinator;
        PurchasedIn = new PeriodFilter(clock, PeriodKind.All);
        PurchasedIn.Changed += (_, _) => ApplyFilters();
        Situation = Situations[0];
    }

    public static IReadOnlyList<Choice<bool?>> Situations { get; } =
    [
        new(true, "Ativos"),
        new(false, "Inativos"),
        new(null, "Todos"),
    ];

    /// <summary>Só os que entregaram mercadoria no período.</summary>
    public PeriodFilter PurchasedIn { get; }

    [ObservableProperty]
    public partial Choice<bool?> Situation { get; set; }

    /// <summary>Quem não cuida das contas a pagar não vê o que se deve a cada fornecedor.</summary>
    public bool ShowsDebts => Services.Access.Has(AccessRight.ManagePayables);

    protected override bool ReloadsForEachUser => true;

    protected override bool HasFilters => PurchasedIn.IsChanged || Situation != Situations[0];

    protected override IReadOnlyList<IRelayCommand> SelectionCommands => [OpenCommand, EditCommand, AddPayableCommand, DeleteCommand];

    public override bool HandleShortcut(Key key, ModifierKeys modifiers) =>
        key == Key.N && modifiers == ModifierKeys.Control ? Run(AddCommand) : base.HandleShortcut(key, modifiers);

    protected override object GetKey(SupplierRow item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Summary.Supplier.Id;
    }

    protected override async Task<PagedResult<SupplierRow>> FetchAsync(PageRequest page)
    {
        var showsDebts = ShowsDebts;
        var found = await _suppliers.SearchAsync(CreateFilter(), page);
        return new PagedResult<SupplierRow>([.. found.Items.Select(summary => new SupplierRow(summary, showsDebts))], found.TotalCount);
    }

    protected override async Task<bool> HasHiddenItemsAsync() =>
        (await _suppliers.SearchAsync(new SupplierFilter { IsActive = null }, new PageRequest(0, 1))).TotalCount > 0;

    protected override Task OnLoadedAsync()
    {
        OnPropertyChanged(nameof(ShowsDebts));
        return Task.CompletedTask;
    }

    protected override void ResetFilters()
    {
        PurchasedIn.Reset();
        Situation = Situations[0];
    }

    private SupplierFilter CreateFilter() => new() { Text = SearchText, IsActive = Situation.Value, PurchasedIn = PurchasedIn.Range };

    partial void OnSituationChanged(Choice<bool?> value) => ApplyFilters();

    [RelayCommand]
    private async Task AddAsync()
    {
        if (await _coordinator.AddSupplierAsync() is { } supplier)
        {
            Services.Notifications.ShowSuccess($"{supplier.Name} foi cadastrado.");
        }
    }

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private Task OpenAsync() => _coordinator.OpenSupplierAsync(Selected!.Summary.Supplier.Id);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private async Task EditAsync() => await _coordinator.EditSupplierAsync(Selected!.Summary.Supplier.Id);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private async Task AddPayableAsync() => await _coordinator.AddPayableAsync(Selected!.Summary.Supplier);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private Task DeleteAsync() => _coordinator.DeleteSupplierAsync(Selected!.Summary.Supplier);

    /// <summary>Grava a lista, com a pesquisa e os filtros da tela.</summary>
    [RelayCommand]
    private async Task ExportAsync() => await _coordinator.ExportAsync(new ExportRequest(ExportKind.Suppliers) { Suppliers = CreateFilter() });
}
