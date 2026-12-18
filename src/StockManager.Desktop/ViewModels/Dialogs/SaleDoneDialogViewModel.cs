using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Venda concluída: o troco a devolver, o que ficou para depois e o comprovante. Enter volta ao caixa para a próxima venda.</summary>
/// <param name="sale">Venda gravada.</param>
/// <param name="change">Troco em dinheiro.</param>
/// <param name="printReceipt">Imprime o comprovante; devolve falso quando a pessoa desiste na janela de impressão.</param>
public sealed partial class SaleDoneDialogViewModel(Sale sale, decimal change, Func<Task<bool>> printReceipt) : DialogViewModel<bool>
{
    public override string Title => $"Venda {sale.NumberText} concluída";

    public override double Width => 480;

    public override ICommand? AcceptCommand => DoneCommand;

    public Sale Sale => sale;

    public string CustomerText => sale.CustomerName;

    public string TotalText => BrazilianFormat.Money(sale.Total);

    public string PaymentText => string.Join(" + ", sale.Payments.Select(payment => payment.InstallmentAmount is { } each
        ? $"{payment.Method.ToDisplayName()} em {payment.Installments}x de {BrazilianFormat.Money(each)}"
        : payment.Method.ToDisplayName()));

    /// <summary>Troco a devolver; vazio quando não há.</summary>
    public string ChangeText => change > 0 ? BrazilianFormat.Money(change) : string.Empty;

    public string PendingText => sale.Outstanding > 0 ? $"Ficou para receber depois: {BrazilianFormat.Money(sale.Outstanding)}." : string.Empty;

    [ObservableProperty]
    public partial string PrintedText { get; private set; } = string.Empty;

    [RelayCommand]
    private async Task PrintAsync()
    {
        if (await printReceipt())
        {
            PrintedText = "Comprovante enviado para a impressora.";
        }
    }

    [RelayCommand]
    private void Done() => Close(true);
}
