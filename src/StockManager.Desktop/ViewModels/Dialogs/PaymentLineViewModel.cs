using CommunityToolkit.Mvvm.ComponentModel;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>
/// Parte do pagamento informada pelo operador. Enquanto ele não digita o recebido, vale o valor inteiro, exceto no boleto, que
/// costuma ser pago depois. Em dinheiro, o cliente pode entregar mais do que o valor: a diferença é o troco.
/// </summary>
public sealed partial class PaymentLineViewModel : ObservableObject
{
    private bool _isSetting;

    public PaymentLineViewModel(IReadOnlyList<Choice<PaymentMethod>> methods, Choice<PaymentMethod> method, decimal amount)
    {
        Methods = methods;
        _isSetting = true;
        Method = method;
        Installments = InstallmentChoices[0];
        Amount = amount;
        Received = DefaultReceived(amount);
        _isSetting = false;
    }

    public static IReadOnlyList<Choice<int>> InstallmentChoices { get; } =
        [.. Enumerable.Range(1, SalePayment.MaxInstallments).Select(count => new Choice<int>(count, count == 1 ? "À vista" : $"{count} parcelas"))];

    public IReadOnlyList<Choice<PaymentMethod>> Methods { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCash), nameof(IsCredit), nameof(IsBankSlip), nameof(HasReference), nameof(ReferenceLabel), nameof(ReceivedLabel), nameof(Change),
        nameof(Pending))]
    public partial Choice<PaymentMethod> Method { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Change), nameof(Pending))]
    public partial decimal? Amount { get; set; }

    /// <summary>Quanto desta parte o operador informa já ter recebido; em dinheiro, quanto o cliente entregou.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Change), nameof(Pending))]
    public partial decimal? Received { get; set; }

    [ObservableProperty]
    public partial Choice<int> Installments { get; set; }

    [ObservableProperty]
    public partial DateOnly? DueDate { get; set; }

    [ObservableProperty]
    public partial string Reference { get; set; } = string.Empty;

    /// <summary>O operador digitou o valor: ele deixa de acompanhar o total da venda.</summary>
    public bool IsAmountTyped { get; private set; }

    public bool IsReceivedTyped { get; private set; }

    public bool IsCash => Method.Value == PaymentMethod.Cash;

    public bool IsCredit => Method.Value == PaymentMethod.CreditCard;

    public string ReceivedLabel => IsCash ? "Valor entregue pelo cliente" : "Já recebido";

    /// <summary>Troco: o que o cliente entregou em dinheiro além do valor desta parte.</summary>
    public decimal Change => IsCash ? Math.Max(0, (Received ?? 0) - (Amount ?? 0)) : 0;

    /// <summary>O que desta parte fica para receber depois.</summary>
    public decimal Pending => Math.Max(0, (Amount ?? 0) - (Received ?? 0));

    public bool IsBankSlip => Method.Value == PaymentMethod.BankSlip;

    /// <summary>Identificador do PIX, do boleto ou da transferência. Cartões não têm: o número deles nunca é guardado.</summary>
    public bool HasReference => !Method.Value.IsCard() && Method.Value != PaymentMethod.Cash;

    public string ReferenceLabel => Method.Value switch
    {
        PaymentMethod.Pix => "Identificador do PIX",
        PaymentMethod.BankSlip => "Número do boleto",
        _ => "Identificador",
    };

    /// <summary>A parte do pagamento como é gravada. O troco não entra no recebido: fica anotado, para o comprovante.</summary>
    public SalePayment ToPayment() => new()
    {
        Method = Method.Value,
        Amount = Amount ?? 0,
        ReceivedAmount = IsCash ? Math.Min(Received ?? 0, Math.Max(0, Amount ?? 0)) : Received ?? 0,
        Installments = IsCredit ? Installments.Value : null,
        DueDate = IsBankSlip ? DueDate : null,
        Reference = HasReference ? Reference : string.Empty,
        Notes = Change > 0 ? $"Recebido em dinheiro: {BrazilianFormat.Money(Received ?? 0)}. Troco: {BrazilianFormat.Money(Change)}." : string.Empty,
    };

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => Method.Name;

    /// <summary>Acompanha o total da venda, enquanto o operador não digitar outro valor.</summary>
    internal void SetAmount(decimal amount)
    {
        _isSetting = true;
        Amount = amount;
        if (!IsReceivedTyped)
        {
            Received = DefaultReceived(amount);
        }

        _isSetting = false;
    }

    /// <summary>Deixa de acompanhar o total, como quando outra forma de pagamento é acrescentada.</summary>
    internal void KeepAmount() => IsAmountTyped = true;

    /// <summary>Volta a acompanhar o total, como quando as outras formas de pagamento são retiradas.</summary>
    internal void FollowTotal(decimal amount)
    {
        IsAmountTyped = false;
        SetAmount(amount);
    }

    partial void OnAmountChanged(decimal? value)
    {
        if (_isSetting)
        {
            return;
        }

        IsAmountTyped = true;
        if (!IsReceivedTyped)
        {
            _isSetting = true;
            Received = DefaultReceived(value ?? 0);
            _isSetting = false;
        }
    }

    partial void OnReceivedChanged(decimal? value) => IsReceivedTyped |= !_isSetting;

    partial void OnMethodChanged(Choice<PaymentMethod> value)
    {
        if (!_isSetting && !IsReceivedTyped)
        {
            _isSetting = true;
            Received = DefaultReceived(Amount ?? 0);
            _isSetting = false;
        }
    }

    private decimal DefaultReceived(decimal amount) => Method.Value == PaymentMethod.BankSlip ? 0 : amount;
}
