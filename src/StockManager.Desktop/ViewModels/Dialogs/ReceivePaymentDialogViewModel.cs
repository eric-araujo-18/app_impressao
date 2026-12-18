using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Services;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Quanto de uma parte do pagamento já foi recebido. É o que o operador informa: nada é conferido com bancos.</summary>
public sealed partial class ReceivePaymentDialogViewModel : EditorDialogViewModel<Sale>
{
    private readonly Sale _sale;
    private readonly SalePayment _payment;
    private readonly ISaleService _sales;

    public ReceivePaymentDialogViewModel(Sale sale, SalePayment payment, ISaleService sales, DialogService dialogs)
        : base(dialogs)
    {
        ArgumentNullException.ThrowIfNull(sale);
        ArgumentNullException.ThrowIfNull(payment);
        _sale = sale;
        _payment = payment;
        _sales = sales;
        Received = payment.ReceivedAmount;
        TrackChanges();
    }

    public override string Title => $"Recebimento da venda {_sale.NumberText}";

    public override double Width => 480;

    public string Method => SaleText.Method(_payment);

    public string Amount => BrazilianFormat.Money(_payment.Amount);

    public decimal Maximum => _payment.Amount;

    [ObservableProperty]
    public partial decimal? Received { get; set; }

    protected override Task<OperationResult<Sale>> SubmitAsync() => _sales.SetReceivedAsync(_sale.Id, _payment.Id, Received ?? 0);

    [RelayCommand]
    private void ReceiveAll() => Received = _payment.Amount;
}
