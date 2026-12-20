using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.Controls;
using StockManager.Desktop.Services;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Venda na ficha do cliente, com tudo o que aconteceu com ela.</summary>
public sealed record SaleHistoryEntry(Sale Sale)
{
    public string Heading => $"Venda {Sale.NumberText} · {SaleText.Moment(Sale.SoldAtUtc)}";

    public string Status => Sale.Status.ToDisplayName();

    public BadgeTone StatusTone => SaleText.Tone(Sale.Status);

    public string Payment => Sale.PaymentStatus.ToDisplayName();

    public BadgeTone PaymentTone => SaleText.Tone(Sale.PaymentStatus);

    public string Total => BrazilianFormat.Money(Sale.NetTotal);

    public IReadOnlyList<string> Items =>
    [
        .. Sale.Items.Select(item =>
        {
            var returned = item.ReturnedQuantity > 0 ? $" ({SaleText.Quantity(item.ReturnedQuantity, item.Unit)} devolvido)" : string.Empty;
            return $"{SaleText.Item(item, item.Quantity)}: {BrazilianFormat.Money(item.Total)}{returned}";
        }),
    ];

    public string Discounts
    {
        get
        {
            if (Sale.TotalDiscount == 0)
            {
                return string.Empty;
            }

            var promotion = Sale.PromotionDiscount > 0 ? $", dos quais {BrazilianFormat.Money(Sale.PromotionDiscount)} de promoção" : string.Empty;
            return $"Descontos: {BrazilianFormat.Money(Sale.TotalDiscount)}{promotion}";
        }
    }

    public string Payments => "Pagamento: " + SaleText.Payments(Sale);

    /// <summary>Devoluções e cancelamento, na ordem em que aconteceram.</summary>
    public IReadOnlyList<string> Events
    {
        get
        {
            var events = Sale.Returns.Select(saleReturn =>
            {
                var items = string.Join("; ", saleReturn.Items.Select(returned =>
                    Sale.Items.Find(item => item.Id == returned.SaleItemId) is { } item
                        ? SaleText.Item(item, returned.Quantity) + (returned.IsDamaged ? " com avaria" : string.Empty)
                        : string.Empty));
                var reason = saleReturn.Reason.Length > 0 ? $" Motivo: {saleReturn.Reason}" : string.Empty;
                return $"Devolução em {SaleText.Day(saleReturn.ReturnedAtUtc)}: {items}, {BrazilianFormat.Money(saleReturn.Amount)}.{reason}";
            }).ToList();
            if (Sale.Status == SaleStatus.Cancelled && Sale.CancelledAtUtc is { } cancelledAt)
            {
                events.Add($"Cancelada em {SaleText.Day(cancelledAt)} por {Sale.CancelledBy}. Motivo: {Sale.CancellationReason}");
            }

            return events;
        }
    }

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"{Heading}, {Total}, {Status}, {Payment}";
}

/// <summary>Ficha do cliente: dados de contato e o histórico completo de compras, em uma tela só.</summary>
public sealed partial class CustomerFileDialogViewModel : DialogViewModel<bool>
{
    private const int PageSize = 20;
    private readonly SalesCoordinator _coordinator;
    private readonly ISaleService _sales;

    public CustomerFileDialogViewModel(Customer customer, SalesCoordinator coordinator, ISaleService sales)
    {
        ArgumentNullException.ThrowIfNull(customer);
        Customer = customer;
        _coordinator = coordinator;
        _sales = sales;
    }

    public override string Title => Customer.Name;

    public override double Width => 1040;

    public override bool IsTall => true;

    [ObservableProperty]
    public partial Customer Customer { get; private set; }

    public string Kind => Customer.Kind.ToDisplayName();

    public string DocumentLabel => Customer.Kind == CustomerKind.Company ? "CNPJ" : "CPF";

    public string Document => TaxDocument.Format(Customer.Document);

    public string Phone => BrazilianFormat.Phone(Customer.Phone);

    public string WhatsApp => BrazilianFormat.Phone(Customer.WhatsApp);

    public string Email => Customer.Email;

    public string BirthDate => BrazilianFormat.Date(Customer.BirthDate);

    public string Address => Customer.Address;

    public string Notes => Customer.Notes;

    public string Since => $"Cliente desde {SaleText.Day(Customer.CreatedAtUtc)}";

    public ObservableCollection<SaleHistoryEntry> History { get; } = [];

    [ObservableProperty]
    public partial string PurchasesText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string BoughtText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string OutstandingText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string LastPurchaseText { get; private set; } = string.Empty;

    /// <summary>Parcelas vencidas, como "2 parcelas vencidas, R$ 66,67".</summary>
    [ObservableProperty]
    public partial string OverdueText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReceiveCommand))]
    public partial bool HasOpen { get; private set; }

    private ReceivableList _open = ReceivableList.Empty;

    [ObservableProperty]
    public partial bool HasNoSales { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadMoreCommand))]
    public partial bool HasMore { get; private set; }

    /// <summary>Lê os totais e a primeira página do histórico.</summary>
    public async Task LoadAsync()
    {
        var summary = await _sales.SummarizeAsync(Filter);
        PurchasesText = summary.Count == 1 ? "1 compra" : $"{summary.Count:N0} compras";
        BoughtText = BrazilianFormat.Money(summary.Total);
        OutstandingText = BrazilianFormat.Money(summary.Outstanding);
        LastPurchaseText = summary.LastSaleAtUtc is { } last ? SaleText.Day(last) : "—";
        _open = await _coordinator.GetOpenReceivablesAsync(Customer.Id);
        HasOpen = _open.Items.Count > 0;
        var overdue = _open.Items.Count(item => item.IsOverdue);
        OverdueText = overdue switch
        {
            0 when HasOpen => $"Nada vencido. Próximo vencimento: {BrazilianFormat.Date(_open.Items.Min(item => item.DueDate))}",
            0 => string.Empty,
            1 => $"1 parcela vencida, {BrazilianFormat.Money(_open.Overdue)}",
            _ => $"{overdue} parcelas vencidas, {BrazilianFormat.Money(_open.Overdue)}",
        };
        History.Clear();
        await LoadMoreAsync();
    }

    private SaleFilter Filter => new() { CustomerId = Customer.Id };

    /// <summary>Traz as compras mais antigas, uma página por vez.</summary>
    [RelayCommand(CanExecute = nameof(HasMore))]
    private async Task LoadMoreAsync()
    {
        var found = await _sales.SearchAsync(Filter, new PageRequest(History.Count / PageSize, PageSize));
        foreach (var sale in found.Items)
        {
            History.Add(new SaleHistoryEntry(sale));
        }

        HasMore = History.Count < found.TotalCount;
        HasNoSales = History.Count == 0;
    }

    /// <summary>Recebe as parcelas em aberto do cliente; o valor pago quita primeiro as que vencem antes.</summary>
    [RelayCommand(CanExecute = nameof(HasOpen))]
    private async Task ReceiveAsync()
    {
        if (await _coordinator.ReceiveAsync(_open.Items) is not null)
        {
            await LoadAsync();
        }
    }

    [RelayCommand]
    private async Task EditAsync()
    {
        if (await _coordinator.EditCustomerAsync(Customer.Id) is { } edited)
        {
            Customer = edited;
            OnPropertyChanged(string.Empty);
        }
    }

    /// <summary>Fecha a ficha e abre o caixa com este cliente.</summary>
    [RelayCommand]
    private void Sell()
    {
        Close(true);
        _coordinator.NewSale(Customer);
    }

    [RelayCommand]
    private async Task OpenSaleAsync(SaleHistoryEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await _coordinator.OpenSaleAsync(entry.Sale.Id);
        await LoadAsync();
    }

    [RelayCommand]
    private void Done() => Close(true);
}
