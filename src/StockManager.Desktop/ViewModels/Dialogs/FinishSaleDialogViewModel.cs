using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>O que a finalização precisa saber da venda montada no caixa.</summary>
/// <param name="Lines">Itens, com as quantidades e a escolha de atacado.</param>
/// <param name="Customer">Cliente escolhido, ou nulo.</param>
/// <param name="Store">Regras da loja: limite de desconto, venda sem estoque e modalidades aceitas.</param>
/// <param name="PublicId">Identificador da venda em andamento: concluir duas vezes devolve a que já foi gravada.</param>
public sealed record FinishSaleData(IReadOnlyList<SaleLineViewModel> Lines, Customer? Customer, StoreSettings Store, Guid PublicId);

/// <summary>Serviços usados pela finalização.</summary>
/// <param name="RefreshPrices">Relê os preços dos itens, quando um deles mudou no cadastro durante a venda.</param>
/// <param name="PickCustomer">Escolhe ou cadastra o cliente, para o carnê e o fiado; nulo quando o operador desiste.</param>
public sealed record FinishSaleServices(
    ISaleService Sales, AccessGuard Guard, AccessControl Access, Func<Task> RefreshPrices, Func<Task<Customer?>> PickCustomer, TimeProvider Clock);

/// <summary>
/// Finalização da venda: desconto no total, a forma de pagamento e, em dinheiro, o valor entregue e o troco. O pagamento acontece fora do
/// StockManager; aqui só se registra como o cliente pagou.
/// </summary>
public sealed partial class FinishSaleDialogViewModel : EditorDialogViewModel<Sale>
{
    private readonly FinishSaleData _data;
    private readonly FinishSaleServices _services;
    private readonly DateOnly _today;

    public FinishSaleDialogViewModel(FinishSaleData data, FinishSaleServices services, DialogService dialogs)
        : base(dialogs)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(services);
        _data = data;
        _services = services;
        _today = DateOnly.FromDateTime(services.Clock.GetLocalNow().DateTime);
        Customer = data.Customer;
        Methods = [.. data.Store.PaymentMethods.Order().Select(method => new Choice<PaymentMethod>(method, method.ToDisplayName()))];
        DiscountType = DiscountTypes[0];
        Payments.CollectionChanged += OnPaymentsChanged;
        if (Methods.Count > 0)
        {
            Payments.Add(new PaymentLineViewModel(Methods, Methods[0], 0, _today));
        }

        Recalculate();
        TrackChanges();
    }

    public override string Title => "Finalizar venda";

    public override double Width => 760;

    public static IReadOnlyList<Choice<DiscountKind>> DiscountTypes { get; } =
        [new(DiscountKind.Amount, "R$", "Desconto em reais"), new(DiscountKind.Percent, "%", "Desconto em percentual")];

    /// <summary>Modalidades aceitas pela loja.</summary>
    public IReadOnlyList<Choice<PaymentMethod>> Methods { get; }

    public bool HasMethods => Methods.Count > 0;

    public ObservableCollection<PaymentLineViewModel> Payments { get; } = [];

    /// <summary>A única forma de pagamento, enquanto o pagamento não é dividido.</summary>
    public PaymentLineViewModel? Payment => Payments.Count == 1 ? Payments[0] : null;

    /// <summary>O cliente paga com mais de uma forma: cada uma aparece com o seu valor.</summary>
    public bool IsSplit => Payments.Count > 1;

    /// <summary>Cliente da venda; pode ser escolhido aqui, como quando o pagamento é no carnê.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CustomerText), nameof(HasCustomer), nameof(CustomerWarning))]
    public partial Customer? Customer { get; private set; }

    public string CustomerText => Customer?.Name ?? Sale.UnidentifiedCustomer;

    public bool HasCustomer => Customer is not null;

    /// <summary>Carnê e fiado sem cliente: a venda não pode ser concluída.</summary>
    public string CustomerWarning => Customer is null && Payments.FirstOrDefault(payment => payment.RequiresCustomer) is { } payment
        ? $"{payment.Method.Name} fica no nome do cliente. Escolha o cliente para concluir a venda."
        : string.Empty;

    public string ItemsText
    {
        get
        {
            var count = _data.Lines.Count;
            return count == 1 ? "1 item" : $"{count} itens";
        }
    }

    [ObservableProperty]
    public partial Choice<DiscountKind> DiscountType { get; set; }

    [ObservableProperty]
    public partial decimal? DiscountValue { get; set; }

    [ObservableProperty]
    public partial string Notes { get; set; } = string.Empty;

    /// <summary>Total que o operador está vendo; a venda só é gravada se o cadastro ainda der o mesmo valor.</summary>
    [ObservableProperty]
    public partial decimal Total { get; private set; }

    [ObservableProperty]
    public partial string SubtotalText { get; private set; } = string.Empty;

    /// <summary>Quanto o atacado e as promoções tiraram do preço de varejo; vazio quando nada.</summary>
    [ObservableProperty]
    public partial string SavingsText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string DiscountText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string TotalText { get; private set; } = string.Empty;

    /// <summary>Aviso de desconto inválido ou acima do limite, antes de concluir.</summary>
    [ObservableProperty]
    public partial string DiscountWarning { get; private set; } = string.Empty;

    /// <summary>Quanto falta distribuir entre as formas de pagamento, ou quanto passou.</summary>
    [ObservableProperty]
    public partial string BalanceText { get; private set; } = string.Empty;

    /// <summary>Troco a devolver ao cliente.</summary>
    [ObservableProperty]
    public partial decimal Change { get; private set; }

    [ObservableProperty]
    public partial string ChangeText { get; private set; } = string.Empty;

    /// <summary>O que fica para receber depois, como no fiado ou no boleto.</summary>
    [ObservableProperty]
    public partial string PendingText { get; private set; } = string.Empty;

    public string LimitText => $"Limite de desconto sem autorização: {BrazilianFormat.Percent(_data.Store.MaxDiscountPercent)}.";

    protected override async Task<OperationResult<Sale>> SubmitAsync()
    {
        if (_data.Lines.Count == 0)
        {
            return Operation.Failure<Sale>("sale.items.required", "Inclua pelo menos um produto na venda.");
        }

        if (CustomerWarning.Length > 0)
        {
            return Operation.Failure<Sale>("payment.customer.required", CustomerWarning);
        }

        var draft = new SaleDraft
        {
            PublicId = _data.PublicId,
            CustomerId = Customer?.Id,
            Items = [.. _data.Lines.Select(line => line.ToDraft())],
            Discount = SaleDiscount,
            Payments = [.. Payments.Select(payment => payment.ToPayment())],
            Notes = Notes,
            ExpectedTotal = Total,
        };
        var result = await _services.Sales.RegisterAsync(draft);
        if (NeedsAuthorization(result))
        {
            // Quem autoriza digita o próprio usuário e senha; a venda guarda o nome dele.
            OperationResult<Sale>? authorized = null;
            await _services.Guard.RunAsync(AccessRight.AuthorizeDiscounts, "conceder desconto acima do limite", async () =>
            {
                authorized = await _services.Sales.RegisterAsync(draft);
            });
            result = authorized ?? result;
        }

        if (result.Issues.Any(issue => issue.Code == "sale.total.changed"))
        {
            await _services.RefreshPrices();
            Recalculate();
        }

        return result;
    }

    private Discount SaleDiscount => new(DiscountType.Value, DiscountValue ?? 0);

    private bool NeedsAuthorization(OperationResult<Sale> result) =>
        !result.Succeeded
        && result.Issues.Any(issue => issue.Code == SaleCalculator.LimitIssue)
        && _services.Access.IsEnforced
        && !_services.Access.Has(AccessRight.AuthorizeDiscounts);

    private void Recalculate()
    {
        var lines = _data.Lines.Select(line => line.ToLine()).ToList();
        var totals = SaleCalculator.Calculate(lines, SaleDiscount);
        Total = totals.Total;
        SubtotalText = BrazilianFormat.Money(totals.Subtotal);
        SavingsText = totals.PromotionDiscount > 0 ? "−" + BrazilianFormat.Money(totals.PromotionDiscount) : string.Empty;
        DiscountText = totals.SaleDiscount > 0 ? "−" + BrazilianFormat.Money(totals.SaleDiscount) : string.Empty;
        TotalText = BrazilianFormat.Money(totals.Total);
        DiscountWarning = DescribeDiscount(lines);
        if (Payments.Count == 1 && !Payments[0].IsAmountTyped)
        {
            Payments[0].SetAmount(Total);
        }

        UpdateBalance();
    }

    private string DescribeDiscount(List<SaleLine> lines)
    {
        var issues = SaleCalculator.CheckDiscounts(lines, SaleDiscount, _data.Store.MaxDiscountPercent);
        if (issues.Count == 0)
        {
            return string.Empty;
        }

        var issue = issues[0];
        if (issue.Code != SaleCalculator.LimitIssue || !_services.Access.IsEnforced)
        {
            return issue.Message;
        }

        return _services.Access.Has(AccessRight.AuthorizeDiscounts)
            ? $"{issue.Message} Você pode concedê-lo: a venda guarda o seu nome como quem autorizou."
            : $"{issue.Message} Ao concluir, será pedida a autorização de quem pode conceder descontos maiores.";
    }

    private void UpdateBalance()
    {
        var distributed = Payments.Sum(payment => payment.Amount ?? 0);
        BalanceText = (Total - distributed) switch
        {
            > 0 and var missing => $"Faltam {BrazilianFormat.Money(missing)} para as formas de pagamento somarem o total.",
            < 0 and var over => $"As formas de pagamento passam do total em {BrazilianFormat.Money(-over)}.",
            _ => string.Empty,
        };
        Change = Payments.Sum(payment => payment.Change);
        ChangeText = Change > 0 ? BrazilianFormat.Money(Change) : string.Empty;
        var pending = Payments.Sum(payment => payment.Pending);
        PendingText = pending switch
        {
            <= 0 => string.Empty,
            _ when Customer is { } customer => $"Fica para receber depois: {BrazilianFormat.Money(pending)}, no nome de {customer.Name}. Acompanhe em A Receber.",
            _ => $"Fica para receber depois: {BrazilianFormat.Money(pending)}. Acompanhe em A Receber.",
        };
        OnPropertyChanged(nameof(CustomerWarning));
    }

    private void OnPaymentsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var payment in e.NewItems?.OfType<PaymentLineViewModel>() ?? [])
        {
            payment.PropertyChanged += OnPaymentChanged;
        }

        foreach (var payment in e.OldItems?.OfType<PaymentLineViewModel>() ?? [])
        {
            payment.PropertyChanged -= OnPaymentChanged;
        }

        OnPropertyChanged(nameof(Payment));
        OnPropertyChanged(nameof(IsSplit));
        RemovePaymentCommand.NotifyCanExecuteChanged();
        MarkChanged();
        UpdateBalance();
    }

    private void OnPaymentChanged(object? sender, PropertyChangedEventArgs e)
    {
        MarkChanged();
        UpdateBalance();
    }

    partial void OnDiscountTypeChanged(Choice<DiscountKind> value) => Recalculate();

    partial void OnDiscountValueChanged(decimal? value) => Recalculate();

    /// <summary>Acrescenta outra forma de pagamento, com o que ainda falta.</summary>
    [RelayCommand]
    private void AddPayment()
    {
        if (Methods.Count == 0)
        {
            return;
        }

        foreach (var payment in Payments)
        {
            payment.KeepAmount();
        }

        var remaining = Math.Max(0, Total - Payments.Sum(payment => payment.Amount ?? 0));
        var used = Payments.Select(payment => payment.Method.Value).ToHashSet();
        var method = Methods.FirstOrDefault(choice => !used.Contains(choice.Value)) ?? Methods[0];
        Payments.Add(new PaymentLineViewModel(Methods, method, remaining, _today));
    }

    /// <summary>Escolhe o cliente da venda, ou cadastra um na hora.</summary>
    [RelayCommand]
    private async Task ChooseCustomerAsync()
    {
        if (await _services.PickCustomer() is { } customer)
        {
            Customer = customer;
            UpdateBalance();
        }
    }

    private bool CanRemovePayment => Payments.Count > 1;

    [RelayCommand(CanExecute = nameof(CanRemovePayment))]
    private void RemovePayment(PaymentLineViewModel payment)
    {
        Payments.Remove(payment);
        if (Payments.Count == 1)
        {
            // Volta a ser uma forma só: ela acompanha o total de novo.
            Payments[0].FollowTotal(Total);
        }
    }
}
