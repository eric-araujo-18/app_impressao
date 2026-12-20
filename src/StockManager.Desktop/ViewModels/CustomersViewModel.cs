using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.Services;

namespace StockManager.Desktop.ViewModels;

/// <summary>Cliente como aparece na lista.</summary>
public sealed record CustomerRow(Customer Customer)
{
    public string Name => Customer.Name;

    public string Kind => Customer.Kind.ToDisplayName();

    public string Document => TaxDocument.Format(Customer.Document);

    /// <summary>Telefone, ou o WhatsApp quando só ele foi informado.</summary>
    public string Phone => BrazilianFormat.Phone(Customer.Phone.Length > 0 ? Customer.Phone : Customer.WhatsApp);

    public string Email => Customer.Email;

    public string City => string.Join(" - ", new[] { Customer.City, Customer.State }.Where(part => part.Length > 0));

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => Document.Length > 0 ? $"{Name}, {Document}" : Name;
}

/// <summary>Cadastro de clientes. A ficha de cada um reúne os dados e o histórico de compras.</summary>
public sealed partial class CustomersViewModel : ListPageViewModel<CustomerRow>
{
    private readonly ICustomerService _customers;
    private readonly SalesCoordinator _coordinator;
    private readonly SheetExporter _sheets;

    public CustomersViewModel(ICustomerService customers, SalesCoordinator coordinator, SheetExporter sheets, PageServices services)
        : base(services, new ListNoun("cliente", "clientes"))
    {
        _customers = customers;
        _coordinator = coordinator;
        _sheets = sheets;
    }

    protected override IReadOnlyList<IRelayCommand> SelectionCommands => [OpenCommand, EditCommand, SellCommand, DeleteCommand];

    public override bool HandleShortcut(Key key, ModifierKeys modifiers) =>
        key == Key.N && modifiers == ModifierKeys.Control ? Run(AddCommand) : base.HandleShortcut(key, modifiers);

    protected override object GetKey(CustomerRow item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Customer.Id;
    }

    protected override async Task<PagedResult<CustomerRow>> FetchAsync(PageRequest page)
    {
        var found = await _customers.SearchAsync(SearchText, page);
        return new PagedResult<CustomerRow>([.. found.Items.Select(customer => new CustomerRow(customer))], found.TotalCount);
    }

    [RelayCommand]
    private async Task AddAsync()
    {
        if (await _coordinator.AddCustomerAsync() is { } customer)
        {
            Services.Notifications.ShowSuccess($"{customer.Name} foi cadastrado.");
        }
    }

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private Task OpenAsync() => _coordinator.OpenCustomerAsync(Selected!.Customer.Id);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private async Task EditAsync() => await _coordinator.EditCustomerAsync(Selected!.Customer.Id);

    /// <summary>Abre uma venda já com este cliente.</summary>
    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private void Sell() => _coordinator.NewSale(Selected!.Customer);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private Task DeleteAsync() => _coordinator.DeleteCustomerAsync(Selected!.Customer);

    /// <summary>Grava os clientes da lista em planilha, com as colunas da importação.</summary>
    [RelayCommand]
    private async Task ExportAsync() => await _sheets.ExportAsync(new ExportRequest(ExportKind.Customers) { CustomerText = SearchText });
}
