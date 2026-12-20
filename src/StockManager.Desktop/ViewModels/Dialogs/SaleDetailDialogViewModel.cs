using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.Controls;
using StockManager.Desktop.Services;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Item de uma venda gravada, com os valores do momento da venda.</summary>
public sealed record SaleItemRow(SaleItem Item)
{
    public string Description => Item.Description;

    public string Code => Item.ProductCode;

    public string Quantity => SaleText.Quantity(Item.Quantity, Item.Unit);

    public string UnitPrice => BrazilianFormat.Money(Item.UnitPrice);

    /// <summary>Preço de venda do cadastro, quando o item saiu em promoção.</summary>
    public string ListPrice => Item.UnitPrice < Item.ListPrice ? $"de {BrazilianFormat.Money(Item.ListPrice)}" : string.Empty;

    public string Discount => Item.Discount + Item.SaleDiscountShare > 0 ? "−" + BrazilianFormat.Money(Item.Discount + Item.SaleDiscountShare) : "—";

    public string Total => BrazilianFormat.Money(Item.Total);

    public string Returned => Item.ReturnedQuantity > 0 ? $"{SaleText.Quantity(Item.ReturnedQuantity, Item.Unit)} devolvido" : string.Empty;

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"{Quantity} × {Description}, {Total}";
}

/// <summary>Parte do pagamento de uma venda gravada.</summary>
/// <param name="Payment">Parte do pagamento.</param>
/// <param name="Open">O que falta receber dela, já abatidas as devoluções.</param>
/// <param name="IsActive">A venda não foi cancelada.</param>
public sealed record PaymentRow(SalePayment Payment, decimal Open, bool IsActive)
{
    public bool CanReceive => IsActive && Open > 0;

    public string Method => SaleText.Method(Payment);

    public string Amount => BrazilianFormat.Money(Payment.Amount);

    public string Installment => Payment.InstallmentAmount is { } each ? $"{Payment.Installments} × {BrazilianFormat.Money(each)}" : string.Empty;

    public string Received => Payment.Receipts.Where(receipt => receipt.IsActive).MaxBy(receipt => receipt.RegisteredAtUtc) is { } last
        ? $"Recebido: {BrazilianFormat.Money(Payment.ReceivedAmount)}, o último em {BrazilianFormat.Date(last.ReceivedOn)}"
        : $"Recebido: {BrazilianFormat.Money(Payment.ReceivedAmount)}";

    public string Status => (IsActive, Open, Payment.Outstanding) switch
    {
        (false, _, _) => "Venda cancelada",
        (_, > 0, _) => $"Falta {BrazilianFormat.Money(Open)}",
        (_, _, > 0) => "Abatido na devolução",
        _ => "Recebido",
    };

    public BadgeTone Tone => !IsActive ? BadgeTone.Neutral : Open > 0 ? BadgeTone.Warning : BadgeTone.Success;

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"{Method}, {Amount}, {Status}";
}

/// <summary>Devolução registrada em uma venda.</summary>
public sealed record ReturnRow(SaleReturn Return, Sale Sale)
{
    public string Heading => $"Devolução em {SaleText.Moment(Return.ReturnedAtUtc)}"
        + (Return.RegisteredBy.Length > 0 ? $", registrada por {Return.RegisteredBy}" : string.Empty);

    public string Items => string.Join("; ", Return.Items.Select(returned =>
        Sale.Items.Find(item => item.Id == returned.SaleItemId) is { } item
            ? SaleText.Item(item, returned.Quantity) + (returned.IsDamaged ? ", com avaria" : string.Empty)
            : string.Empty));

    public string Amount => BrazilianFormat.Money(Return.Amount);

    public string Refund => Return.RefundAmount > 0
        ? $"Devolvido ao cliente: {BrazilianFormat.Money(Return.RefundAmount)}"
        : "Abatido do que faltava receber";

    public string Reason => Return.Reason.Length > 0 ? $"Motivo: {Return.Reason}" : string.Empty;

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"{Heading}, {Amount}";
}

/// <summary>Venda gravada: itens, pagamentos, devoluções e o que ainda pode ser feito com ela.</summary>
public sealed partial class SaleDetailDialogViewModel : DialogViewModel<bool>
{
    private readonly SalesCoordinator _coordinator;

    public SaleDetailDialogViewModel(Sale sale, SalesCoordinator coordinator)
    {
        ArgumentNullException.ThrowIfNull(sale);
        _coordinator = coordinator;
        Sale = sale;
        Show(sale);
    }

    public override string Title => $"Venda {Sale.NumberText}";

    public override double Width => 1000;

    public override bool IsTall => true;

    [ObservableProperty]
    public partial Sale Sale { get; private set; }

    public ObservableCollection<SaleItemRow> Items { get; } = [];

    public ObservableCollection<PaymentRow> Payments { get; } = [];

    public ObservableCollection<ReturnRow> Returns { get; } = [];

    public string SoldAt => SaleText.Moment(Sale.SoldAtUtc);

    public string Customer => Sale.CustomerName;

    public string RegisteredBy => Sale.RegisteredBy.Length > 0 ? Sale.RegisteredBy : "—";

    public string Status => Sale.Status.ToDisplayName();

    public BadgeTone StatusTone => SaleText.Tone(Sale.Status);

    public string Payment => Sale.PaymentStatus.ToDisplayName();

    public BadgeTone PaymentTone => SaleText.Tone(Sale.PaymentStatus);

    public string Subtotal => BrazilianFormat.Money(Sale.Subtotal);

    public string PromotionDiscount => Sale.PromotionDiscount > 0 ? "−" + BrazilianFormat.Money(Sale.PromotionDiscount) : "—";

    public string OperatorDiscount => Sale.ItemDiscount + Sale.SaleDiscount > 0 ? "−" + BrazilianFormat.Money(Sale.ItemDiscount + Sale.SaleDiscount) : "—";

    public string Total => BrazilianFormat.Money(Sale.Total);

    public string Returned => Sale.ReturnedTotal > 0 ? "−" + BrazilianFormat.Money(Sale.ReturnedTotal) : "—";

    public string NetTotal => BrazilianFormat.Money(Sale.NetTotal);

    public string Received => BrazilianFormat.Money(Sale.NetReceived);

    public string Outstanding => BrazilianFormat.Money(Sale.Outstanding);

    public string DiscountAuthorization => Sale.DiscountAuthorizedBy.Length > 0
        ? $"Desconto acima do limite autorizado por {Sale.DiscountAuthorizedBy}."
        : string.Empty;

    public string Cancellation => Sale.Status == SaleStatus.Cancelled && Sale.CancelledAtUtc is { } cancelledAt
        ? $"Cancelada em {SaleText.Moment(cancelledAt)} por {Sale.CancelledBy}. Motivo: {Sale.CancellationReason}"
        : string.Empty;

    public string Notes => Sale.Notes;

    public bool HasReturns => Returns.Count > 0;

    public bool HasCarne => FinanceDocuments.HasCarne(Sale);

    /// <summary>Concluídas e devolvidas em parte ainda aceitam devolução e cancelamento.</summary>
    public bool CanChange => Sale.Status is SaleStatus.Completed or SaleStatus.PartiallyReturned;

    private void Show(Sale sale)
    {
        Sale = sale;
        Items.Clear();
        foreach (var item in sale.Items)
        {
            Items.Add(new SaleItemRow(item));
        }

        Payments.Clear();

        // O que falta de cada parte, depois das devoluções; a data só importaria para saber o que venceu.
        var open = Receivables.Build(sale, DateOnly.MinValue, TimeZoneInfo.Local).ToDictionary(item => item.Payment.Id, item => item.Open);
        foreach (var payment in sale.Payments)
        {
            Payments.Add(new PaymentRow(payment, open.GetValueOrDefault(payment.Id), sale.Status != SaleStatus.Cancelled));
        }

        Returns.Clear();
        foreach (var saleReturn in sale.Returns)
        {
            Returns.Add(new ReturnRow(saleReturn, sale));
        }

        OnPropertyChanged(string.Empty);
        ReturnItemsCommand.NotifyCanExecuteChanged();
        CancelSaleCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task ReturnItemsAsync()
    {
        if (await _coordinator.ReturnAsync(Sale.Id) is { } changed)
        {
            Show(changed);
        }
    }

    [RelayCommand(CanExecute = nameof(CanChange))]
    private async Task CancelSaleAsync()
    {
        if (await _coordinator.CancelAsync(Sale.Id) is { } changed)
        {
            Show(changed);
        }
    }

    [RelayCommand]
    private async Task ReceiveAsync(PaymentRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (await _coordinator.ReceiveAsync(Sale.Id, row.Payment.Id) is { } changed)
        {
            Show(changed);
        }
    }

    [RelayCommand]
    private async Task PrintReceiptAsync() => await _coordinator.PrintReceiptAsync(Sale.Id);

    [RelayCommand]
    private async Task PrintCarneAsync() => await _coordinator.PrintCarneAsync(Sale.Id);

    [RelayCommand]
    private void Done() => Close(true);
}
