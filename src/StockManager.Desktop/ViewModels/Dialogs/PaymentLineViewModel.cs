using CommunityToolkit.Mvvm.ComponentModel;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>
/// Parte do pagamento informada pelo operador. Enquanto ele não digita o recebido, vale o valor inteiro, exceto no que costuma ser pago
/// depois, como boleto, carnê, cheque e fiado. Em dinheiro, o cliente pode entregar mais do que o valor: a diferença é o troco.
/// </summary>
public sealed partial class PaymentLineViewModel : ObservableObject
{
    /// <summary>Parcelas sugeridas ao escolher o carnê.</summary>
    public const int DefaultCarneInstallments = 3;

    private readonly DateOnly _today;
    private bool _isSetting;

    public PaymentLineViewModel(IReadOnlyList<Choice<PaymentMethod>> methods, Choice<PaymentMethod> method, decimal amount, DateOnly today)
    {
        Methods = methods;
        _today = today;
        _isSetting = true;
        Method = method;
        Installments = InstallmentChoices[0];
        CarneInstallments = CarneChoices[DefaultCarneInstallments - 1];
        Amount = amount;
        Received = DefaultReceived(amount);
        DueDate = DefaultDueDate(method.Value);
        _isSetting = false;
    }

    public static IReadOnlyList<Choice<int>> InstallmentChoices { get; } =
        [.. Enumerable.Range(1, SalePayment.MaxInstallments).Select(count => new Choice<int>(count, count == 1 ? "À vista" : $"{count} parcelas"))];

    public static IReadOnlyList<Choice<int>> CarneChoices { get; } =
        [.. Enumerable.Range(1, SalePayment.MaxInstallments).Select(count => new Choice<int>(count, count == 1 ? "1 parcela" : $"{count} parcelas"))];

    public IReadOnlyList<Choice<PaymentMethod>> Methods { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCash), nameof(IsCredit), nameof(IsBankSlip), nameof(IsCarne), nameof(IsCheque), nameof(HasDueDate), nameof(DueDateLabel), nameof(ShowsReceived),
        nameof(RequiresCustomer), nameof(HasReference), nameof(ReferenceLabel), nameof(ReceivedLabel), nameof(Change), nameof(Pending), nameof(Schedule))]
    public partial Choice<PaymentMethod> Method { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Change), nameof(Pending), nameof(Schedule))]
    public partial decimal? Amount { get; set; }

    /// <summary>Quanto desta parte o operador informa já ter recebido; em dinheiro, quanto o cliente entregou.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Change), nameof(Pending))]
    public partial decimal? Received { get; set; }

    [ObservableProperty]
    public partial Choice<int> Installments { get; set; }

    /// <summary>Parcelas do carnê, todas mensais.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Schedule))]
    public partial Choice<int> CarneInstallments { get; set; }

    /// <summary>Vencimento do boleto, do fiado e do cheque, ou o primeiro vencimento do carnê.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Schedule))]
    public partial DateOnly? DueDate { get; set; }

    [ObservableProperty]
    public partial string Reference { get; set; } = string.Empty;

    /// <summary>O operador digitou o valor: ele deixa de acompanhar o total da venda.</summary>
    public bool IsAmountTyped { get; private set; }

    public bool IsReceivedTyped { get; private set; }

    public bool IsCash => Method.Value == PaymentMethod.Cash;

    public bool IsCredit => Method.Value == PaymentMethod.CreditCard;

    public bool IsCarne => Method.Value == PaymentMethod.Carne;

    public bool IsCheque => Method.Value == PaymentMethod.Cheque;

    /// <summary>Carnê e fiado ficam no nome do cliente.</summary>
    public bool RequiresCustomer => Method.Value.RequiresCustomer();

    public bool HasDueDate => Method.Value is PaymentMethod.BankSlip or PaymentMethod.Carne or PaymentMethod.Cheque or PaymentMethod.StoreTab;

    public string DueDateLabel => Method.Value switch
    {
        PaymentMethod.Carne => "Primeiro vencimento",
        PaymentMethod.Cheque => "Bom para",
        PaymentMethod.StoreTab => "Pagar até",
        _ => "Vencimento",
    };

    /// <summary>No carnê e no fiado nada é recebido na hora: uma entrada é outra forma de pagamento.</summary>
    public bool ShowsReceived => !RequiresCustomer;

    public string ReceivedLabel => IsCash ? "Valor entregue pelo cliente" : "Já recebido";

    /// <summary>Parcelas e vencimentos do carnê, como "3 parcelas mensais de R$ 33,34, de 18/01/2027 a 18/03/2027".</summary>
    public string Schedule
    {
        get
        {
            if (!IsCarne || Amount is not > 0 || DueDate is not { } first)
            {
                return string.Empty;
            }

            var count = CarneInstallments.Value;
            var parts = Money.Allocate(Amount.Value, [.. Enumerable.Repeat(1m, count)]);
            var dates = Receivables.DueDates(first, count);
            if (count == 1)
            {
                return $"1 parcela de {BrazilianFormat.Money(parts[0])}, que vence em {BrazilianFormat.Date(first)}.";
            }

            var each = parts[0] == parts[^1]
                ? $"{count} parcelas mensais de {BrazilianFormat.Money(parts[^1])}"
                : $"{count} parcelas mensais de {BrazilianFormat.Money(parts[^1])} (a primeira de {BrazilianFormat.Money(parts[0])})";
            return $"{each}, de {BrazilianFormat.Date(dates[0])} a {BrazilianFormat.Date(dates[^1])}.";
        }
    }

    /// <summary>Troco: o que o cliente entregou em dinheiro além do valor desta parte.</summary>
    public decimal Change => IsCash ? Math.Max(0, (Received ?? 0) - (Amount ?? 0)) : 0;

    /// <summary>O que desta parte fica para receber depois.</summary>
    public decimal Pending => Math.Max(0, (Amount ?? 0) - (Received ?? 0));

    public bool IsBankSlip => Method.Value == PaymentMethod.BankSlip;

    /// <summary>
    /// Identificador do PIX, do boleto, da transferência ou o número do cheque. Cartões não têm: o número deles nunca é guardado. Carnê e
    /// fiado são identificados pela venda e pela parcela.
    /// </summary>
    public bool HasReference => !Method.Value.IsCard() && Method.Value is not (PaymentMethod.Cash or PaymentMethod.Carne or PaymentMethod.StoreTab);

    public string ReferenceLabel => Method.Value switch
    {
        PaymentMethod.Pix => "Identificador do PIX",
        PaymentMethod.BankSlip => "Número do boleto",
        PaymentMethod.Cheque => "Banco e número do cheque",
        _ => "Identificador",
    };

    /// <summary>A parte do pagamento como é gravada. O troco não entra no recebido: fica anotado, para o comprovante.</summary>
    public SalePayment ToPayment() => new()
    {
        Method = Method.Value,
        Amount = Amount ?? 0,
        ReceivedAmount = IsCash ? Math.Min(Received ?? 0, Math.Max(0, Amount ?? 0)) : ShowsReceived ? Received ?? 0 : 0,
        Installments = IsCredit ? Installments.Value : IsCarne ? CarneInstallments.Value : null,
        DueDate = HasDueDate ? DueDate : null,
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
        if (_isSetting)
        {
            return;
        }

        _isSetting = true;
        if (!IsReceivedTyped || !ShowsReceived)
        {
            Received = DefaultReceived(Amount ?? 0);
            IsReceivedTyped = false;
        }

        DueDate = DefaultDueDate(value.Value);
        _isSetting = false;
    }

    private decimal DefaultReceived(decimal amount) => Method.Value.IsDeferred() ? 0 : amount;

    /// <summary>Carnê vence em um mês; boleto e fiado, em 30 dias; o cheque, hoje, como à vista.</summary>
    private DateOnly? DefaultDueDate(PaymentMethod method) => method switch
    {
        PaymentMethod.Carne => _today.AddMonths(1),
        PaymentMethod.BankSlip or PaymentMethod.StoreTab => _today.AddDays(30),
        PaymentMethod.Cheque => _today,
        _ => null,
    };
}
