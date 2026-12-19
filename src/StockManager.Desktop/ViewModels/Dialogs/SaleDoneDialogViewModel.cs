using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>
/// Venda concluída: o troco a devolver, o que ficou para depois, o comprovante e o carnê. Enter volta ao caixa para a próxima venda.
/// </summary>
/// <param name="sale">Venda gravada.</param>
/// <param name="change">Troco em dinheiro.</param>
/// <param name="printReceipt">Imprime o comprovante; devolve falso quando a pessoa desiste na janela de impressão.</param>
/// <param name="printCarne">Imprime o carnê; devolve falso quando a pessoa desiste na janela de impressão.</param>
public sealed partial class SaleDoneDialogViewModel(Sale sale, decimal change, Func<Task<bool>> printReceipt, Func<bool> printCarne) : DialogViewModel<bool>
{
    public override string Title => $"Venda {sale.NumberText} concluída";

    /// <summary>Mais larga com o carnê, para caber o botão de imprimi-lo.</summary>
    public override double Width => HasCarne ? 600 : 480;

    public override ICommand? AcceptCommand => DoneCommand;

    public Sale Sale => sale;

    public string CustomerText => sale.CustomerName;

    public string TotalText => BrazilianFormat.Money(sale.Total);

    public string PaymentText => string.Join(" + ", sale.Payments
        .Where(payment => payment.InstallmentNumber is null or 1)
        .Select(payment => payment switch
        {
            { IsInstallment: true } => $"{payment.Method.ToDisplayName()} em {payment.Installments}x",
            { InstallmentAmount: { } each } => $"{payment.Method.ToDisplayName()} em {payment.Installments}x de {BrazilianFormat.Money(each)}",
            _ => payment.Method.ToDisplayName(),
        }));

    /// <summary>A venda tem carnê para imprimir e entregar ao cliente.</summary>
    public bool HasCarne => sale.Payments.Exists(payment => payment.IsInstallment);

    /// <summary>Primeira parcela do carnê, para lembrar o cliente.</summary>
    public string CarneText => sale.Payments.Find(payment => payment.IsInstallment) is { } first
        ? $"Carnê em {first.Installments}x no nome de {sale.CustomerName}. Primeira parcela: {BrazilianFormat.Money(first.Amount)}, vence em {BrazilianFormat.Date(first.DueDate)}."
        : string.Empty;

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
    private void PrintCarne()
    {
        if (printCarne())
        {
            PrintedText = "Carnê enviado para a impressora.";
        }
    }

    [RelayCommand]
    private void Done() => Close(true);
}
