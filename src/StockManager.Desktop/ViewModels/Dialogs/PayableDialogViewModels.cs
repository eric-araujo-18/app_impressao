using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.Controls;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Conta a pagar como aparece nas listas e no pagamento.</summary>
/// <param name="Item">Conta.</param>
/// <param name="Today">Dia de hoje na loja, para contar o atraso.</param>
public sealed record PayableRow(Payable Item, DateOnly Today)
{
    /// <summary>Descrição, ou a categoria quando a conta não tem descrição.</summary>
    public string Title => Item.Title;

    public string Supplier => Item.SupplierName;

    public string Category => Item.Category.ToDisplayName();

    /// <summary>Fornecedor e documento, abaixo do título.</summary>
    public string Detail => string.Join(" · ", new[] { Item.SupplierName, Item.Document.Length > 0 ? $"Doc. {Item.Document}" : string.Empty }
        .Where(part => part.Length > 0));

    /// <summary>"Parcela 2/3", ou "Pagamento único" para a conta que não foi dividida.</summary>
    public string Installment => Item.IsInstallment ? $"Parcela {Item.InstallmentText}" : "Pagamento único";

    /// <summary>" · parcela 2/3" depois do nome da conta; vazio para a conta que não foi dividida.</summary>
    public string InstallmentSuffix => Item.IsInstallment ? $" · parcela {Item.InstallmentText}" : string.Empty;

    public string DueDate => BrazilianFormat.Date(Item.DueOn);

    public string Amount => BrazilianFormat.Money(Item.Amount);

    public string Paid => Item.Paid > 0 ? BrazilianFormat.Money(Item.Paid) : "—";

    /// <summary>Dia do último pagamento.</summary>
    public string LastPaidOn => Item.Payments.Where(payment => payment.IsActive).MaxBy(payment => payment.RegisteredAtUtc) is { } last
        ? $"em {BrazilianFormat.Date(last.PaidOn)}"
        : string.Empty;

    public string Open => Item.IsCancelled ? "—" : BrazilianFormat.Money(Item.Open);

    public string Status => Item.GetStatus(Today).ToDisplayName();

    public BadgeTone Tone => Item.GetStatus(Today) switch
    {
        PayableStatus.Overdue => BadgeTone.Danger,
        PayableStatus.Partial => BadgeTone.Warning,
        PayableStatus.OnTime => BadgeTone.Info,
        PayableStatus.Paid => BadgeTone.Success,
        _ => BadgeTone.Neutral,
    };

    /// <summary>Dias de atraso das vencidas.</summary>
    public string Late => (Today.DayNumber - Item.DueOn.DayNumber) switch
    {
        _ when !Item.IsOverdue(Today) => string.Empty,
        1 => "1 dia de atraso",
        var days => $"{days} dias de atraso",
    };

    /// <summary>Quanto falta para vencer, nas que vencem nos próximos dias.</summary>
    public string Soon => (Item.DueOn.DayNumber - Today.DayNumber) switch
    {
        _ when !Item.IsOpen => string.Empty,
        0 => "Vence hoje",
        1 => "Vence amanhã",
        > 1 and < PayableSummary.DueSoonDays and var days => $"Vence em {days} dias",
        _ => string.Empty,
    };

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"{Payables.Describe(Item)}, {Supplier}, vence {DueDate}, falta {Open}, {Status}";
}

/// <summary>Uma parcela prevista no lançamento, antes de gravar.</summary>
/// <param name="Number">Parcela, como "2/3".</param>
/// <param name="DueDate">Vencimento.</param>
/// <param name="Amount">Valor.</param>
public sealed record PayablePreview(string Number, string DueDate, string Amount)
{
    public override string ToString() => $"Parcela {Number}, vence {DueDate}, {Amount}";
}

/// <summary>
/// Lançamento de conta a pagar: só o valor e o vencimento são obrigatórios. Uma compra a prazo vira várias parcelas de uma vez, com o valor
/// dividido; uma despesa fixa, como o aluguel, pode ser repetida nos meses seguintes. Na alteração, mexe só na conta escolhida.
/// </summary>
public sealed partial class PayableDialogViewModel : EditorDialogViewModel<IReadOnlyList<Payable>>
{
    private const int PreviewLimit = 12;
    private readonly IPayableService _payables;
    private readonly Func<Task<Supplier?>> _addSupplier;
    private readonly Payable? _original;
    private List<Supplier> _suppliers;

    /// <param name="original">Conta a alterar; nula para lançar uma nova.</param>
    /// <param name="suppliers">Fornecedores ativos, para a escolha.</param>
    /// <param name="supplierId">Fornecedor já escolhido, como a partir da ficha dele.</param>
    /// <param name="payables">Contas a pagar.</param>
    /// <param name="addSupplier">Cadastra um fornecedor sem sair da janela.</param>
    /// <param name="today">Dia de hoje na loja.</param>
    /// <param name="dialogs">Janelas.</param>
    public PayableDialogViewModel(
        Payable? original,
        IReadOnlyList<Supplier> suppliers,
        int? supplierId,
        IPayableService payables,
        Func<Task<Supplier?>> addSupplier,
        DateOnly today,
        DialogService dialogs)
        : base(dialogs)
    {
        ArgumentNullException.ThrowIfNull(suppliers);
        _original = original;
        _payables = payables;
        _addSupplier = addSupplier;
        _suppliers = [.. suppliers];

        // Um fornecedor desativado continua aparecendo nas contas antigas dele.
        if (original?.Supplier is { } current && !_suppliers.Exists(supplier => supplier.Id == current.Id))
        {
            _suppliers.Add(current);
        }

        SupplierChoices = CreateSupplierChoices(_suppliers);
        var chosen = original?.SupplierId ?? supplierId;
        Supplier = SupplierChoices.FirstOrDefault(choice => choice.Value == chosen) ?? SupplierChoices[0];
        Category = Categories.Single(category => category.Value == (original?.Category ?? PayableCategory.Merchandise));
        Description = original?.Description ?? string.Empty;
        Document = original?.Document ?? string.Empty;
        Amount = original?.Amount;
        FirstDueOn = original?.DueOn ?? today.AddDays(30);
        Notes = original?.Notes ?? string.Empty;
        Installments = InstallmentChoices[0];
        Interval = IntervalChoices[0];
        TrackChanges();
    }

    public override string Title => _original is null ? "Nova conta a pagar" : $"Alterar {Payables.Describe(_original)}";

    public override double Width => 720;

    public bool IsNew => _original is null;

    /// <summary>Parcela de uma conta já lançada, como "Parcela 2 de 3": as outras são alteradas uma a uma.</summary>
    public string InstallmentNote => _original is { IsInstallment: true } payable
        ? $"Parcela {payable.InstallmentNumber} de {payable.InstallmentCount}. As outras parcelas continuam como estão."
        : string.Empty;

    /// <summary>Já pago, quando a conta alterada tem pagamentos: o valor não pode ficar abaixo disso.</summary>
    public string PaidNote => _original is { Paid: > 0 } payable ? $"Já foram pagos {BrazilianFormat.Money(payable.Paid)} desta conta." : string.Empty;

    public static IReadOnlyList<Choice<PayableCategory>> Categories { get; } =
        [.. Enum.GetValues<PayableCategory>().Select(category => new Choice<PayableCategory>(category, category.ToDisplayName()))];

    public static IReadOnlyList<Choice<int>> InstallmentChoices { get; } =
        [.. Enumerable.Range(1, Payable.MaxInstallments).Select(count => new Choice<int>(count, count == 1 ? "Uma vez só" : $"{count} parcelas"))];

    public static IReadOnlyList<Choice<int?>> IntervalChoices { get; } =
    [
        .. Payables.Intervals.Select(days => new Choice<int?>(days, days switch
        {
            null => "Todo mês, no mesmo dia",
            7 => "Toda semana",
            _ => $"A cada {days} dias",
        })),
    ];

    [ObservableProperty]
    public partial IReadOnlyList<Choice<int?>> SupplierChoices { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SupplierTerms))]
    public partial Choice<int?> Supplier { get; set; }

    /// <summary>Condições combinadas com o fornecedor, para lembrar o prazo na hora de lançar.</summary>
    public string SupplierTerms => _suppliers.Find(supplier => supplier.Id == Supplier.Value) is { PaymentTerms.Length: > 0 } found
        ? $"Condições combinadas com {found.Name}: {found.PaymentTerms}."
        : string.Empty;

    [ObservableProperty]
    public partial Choice<PayableCategory> Category { get; set; }

    [ObservableProperty]
    public partial string Description { get; set; }

    [ObservableProperty]
    public partial string Document { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview), nameof(PreviewText))]
    public partial decimal? Amount { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview), nameof(PreviewText))]
    public partial DateOnly? FirstDueOn { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview), nameof(PreviewText), nameof(HasInstallments), nameof(AmountLabel))]
    public partial Choice<int> Installments { get; set; }

    /// <summary>Verdadeiro quando o valor é repetido em cada parcela, como o aluguel; falso quando é dividido entre elas.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview), nameof(PreviewText), nameof(IsSplit), nameof(AmountLabel))]
    public partial bool IsRepeated { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview), nameof(PreviewText))]
    public partial Choice<int?> Interval { get; set; }

    [ObservableProperty]
    public partial string Notes { get; set; }

    public bool IsSplit
    {
        get => !IsRepeated;
        set => IsRepeated = !value;
    }

    public bool HasInstallments => IsNew && Installments.Value > 1;

    public string AmountLabel => HasInstallments && IsRepeated ? "Valor de cada parcela" : HasInstallments ? "Valor total" : "Valor";

    /// <summary>Parcelas que serão lançadas, com vencimento e valor.</summary>
    public IReadOnlyList<PayablePreview> Preview
    {
        get
        {
            if (!HasInstallments || FirstDueOn is not { } first)
            {
                return [];
            }

            var count = Installments.Value;
            var dates = Payables.DueDates(first, count, Interval.Value);
            var amounts = Amount is > 0 and var amount ? Payables.Amounts(amount, count, Mode) : null;
            return
            [
                .. Enumerable.Range(0, Math.Min(count, PreviewLimit)).Select(index => new PayablePreview(
                    $"{index + 1}/{count}",
                    BrazilianFormat.Date(dates[index]),
                    amounts is null ? "—" : BrazilianFormat.Money(amounts[index]))),
            ];
        }
    }

    /// <summary>Resumo das parcelas, como "3 parcelas de 10/01/2027 a 10/03/2027, total de R$ 300,00".</summary>
    public string PreviewText
    {
        get
        {
            if (!HasInstallments || FirstDueOn is not { } first)
            {
                return string.Empty;
            }

            var count = Installments.Value;
            var dates = Payables.DueDates(first, count, Interval.Value);
            var total = Amount is > 0 and var amount ? Payables.Amounts(amount, count, Mode).Sum() : 0;
            var range = $"{count} parcelas, de {BrazilianFormat.Date(dates[0])} a {BrazilianFormat.Date(dates[^1])}";
            var more = count > PreviewLimit ? $" (mostrando as {PreviewLimit} primeiras)" : string.Empty;
            return total > 0 ? $"{range}, total de {BrazilianFormat.Money(total)}{more}." : $"{range}{more}.";
        }
    }

    private InstallmentMode Mode => IsRepeated ? InstallmentMode.Repeat : InstallmentMode.Split;

    protected override bool IsPresentation(string? propertyName) => propertyName is nameof(SupplierChoices) or nameof(Preview) or nameof(PreviewText)
        or nameof(SupplierTerms) or nameof(HasInstallments) or nameof(AmountLabel) or nameof(IsSplit);

    protected override async Task<OperationResult<IReadOnlyList<Payable>>> SubmitAsync()
    {
        if (Amount is not > 0)
        {
            return Operation.Failure<IReadOnlyList<Payable>>("payable.amount.required", "Informe o valor da conta.");
        }

        if (FirstDueOn is not { } due)
        {
            return Operation.Failure<IReadOnlyList<Payable>>("payable.due.required", "Informe o vencimento.");
        }

        if (_original is { } original)
        {
            var edited = original.Clone();
            edited.SupplierId = Supplier.Value;
            edited.Category = Category.Value;
            edited.Description = Description;
            edited.Document = Document;
            edited.Amount = Amount.Value;
            edited.DueOn = due;
            edited.Notes = Notes;
            var changed = await _payables.UpdateAsync(edited);
            return changed.Succeeded ? Operation.Success<IReadOnlyList<Payable>>([changed.Value!]) : Operation.Failure<IReadOnlyList<Payable>>(changed.Issues);
        }

        return await _payables.AddAsync(new PayableDraft
        {
            SupplierId = Supplier.Value,
            Category = Category.Value,
            Description = Description,
            Document = Document,
            Amount = Amount.Value,
            FirstDueOn = due,
            Installments = Installments.Value,
            Mode = Mode,
            IntervalDays = Interval.Value,
            Notes = Notes,
        });
    }

    private static List<Choice<int?>> CreateSupplierChoices(IEnumerable<Supplier> suppliers) =>
    [
        new(null, "Sem fornecedor"),
        .. suppliers.OrderBy(supplier => supplier.Name, StringComparer.CurrentCultureIgnoreCase).Select(supplier => new Choice<int?>(supplier.Id, supplier.Name)),
    ];

    /// <summary>Cadastra um fornecedor e já o escolhe.</summary>
    [RelayCommand]
    private async Task AddSupplierAsync()
    {
        if (await _addSupplier() is not { } added)
        {
            return;
        }

        _suppliers.RemoveAll(supplier => supplier.Id == added.Id);
        _suppliers.Add(added);
        SupplierChoices = CreateSupplierChoices(_suppliers);
        Supplier = SupplierChoices.First(choice => choice.Value == added.Id);
    }
}

/// <summary>
/// Pagamento de contas: quanto foi pago, quando e como. O valor quita primeiro as que vencem antes; o que não quita uma conta fica nela
/// como pagamento parcial. Em dinheiro, a saída pode ser lançada no caixa aberto como despesa.
/// </summary>
public sealed partial class PayDialogViewModel : EditorDialogViewModel<IReadOnlyList<Payable>>
{
    private readonly IPayableService _payables;
    private readonly Guid _batchId = Guid.NewGuid();

    /// <param name="chosen">Contas escolhidas; as já pagas ficam de fora.</param>
    /// <param name="isCashOpen">Verdadeiro quando há caixa aberto, para a saída da gaveta.</param>
    /// <param name="payables">Contas a pagar.</param>
    /// <param name="today">Dia de hoje na loja.</param>
    /// <param name="dialogs">Janelas.</param>
    public PayDialogViewModel(IReadOnlyList<Payable> chosen, bool isCashOpen, IPayableService payables, DateOnly today, DialogService dialogs)
        : base(dialogs)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        _payables = payables;
        IsCashOpen = isCashOpen;
        Rows = [.. chosen.Where(payable => payable.IsOpen).OrderBy(payable => payable.DueOn).ThenBy(payable => payable.Id).Select(payable => new PayableRow(payable, today))];
        Method = Methods[0];
        PaidOn = today;
        Amount = Total;
        FromCashRegister = isCashOpen;
        TrackChanges();
    }

    public override string Title => Rows.Select(row => row.Supplier).Distinct().ToList() is [{ Length: > 0 } supplier] ? $"Pagar a {supplier}" : "Pagar contas";

    public override double Width => 640;

    /// <summary>As formas mais usadas para pagar fornecedores e despesas primeiro.</summary>
    public static IReadOnlyList<Choice<PaymentMethod>> Methods { get; } =
    [
        .. new[]
        {
            PaymentMethod.Pix, PaymentMethod.BankSlip, PaymentMethod.Cash, PaymentMethod.BankTransfer, PaymentMethod.DebitCard,
            PaymentMethod.CreditCard, PaymentMethod.BankDeposit, PaymentMethod.Cheque, PaymentMethod.Other,
        }
        .Where(Payables.CanPayWith)
        .Select(method => new Choice<PaymentMethod>(method, method.ToDisplayName())),
    ];

    public IReadOnlyList<PayableRow> Rows { get; }

    public decimal Total => Rows.Sum(row => row.Item.Open);

    public string TotalText => BrazilianFormat.Money(Total);

    public string CountText => Rows.Count == 1 ? "1 conta" : $"{Rows.Count} contas";

    public bool IsCashOpen { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AllocationText))]
    public partial decimal? Amount { get; set; }

    [ObservableProperty]
    public partial DateOnly? PaidOn { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCash), nameof(CashNote))]
    public partial Choice<PaymentMethod> Method { get; set; }

    /// <summary>O dinheiro saiu da gaveta: o pagamento vira uma despesa no caixa aberto.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CashNote))]
    public partial bool FromCashRegister { get; set; }

    [ObservableProperty]
    public partial string Notes { get; set; } = string.Empty;

    public bool IsCash => Method.Value == PaymentMethod.Cash;

    public string CashNote => !IsCash ? string.Empty
        : !IsCashOpen ? "O caixa está fechado: o pagamento fica registrado aqui, sem mexer no caixa."
        : FromCashRegister ? "A saída entra no caixa aberto como despesa, e o valor esperado na gaveta diminui."
        : "O caixa não muda: use quando o dinheiro não saiu da gaveta.";

    /// <summary>O que o valor digitado quita, como "Quita a parcela 1/3 e paga R$ 10,00 da 2/3. Fica faltando R$ 56,67."</summary>
    public string AllocationText
    {
        get
        {
            if (Amount is not > 0 || Rows.Count == 0)
            {
                return string.Empty;
            }

            if (Amount > Total)
            {
                return $"O valor passa do que está em aberto ({TotalText}).";
            }

            var lines = Payables.Allocate(Rows.Select(row => row.Item), Amount.Value);
            var parts = new List<string>();
            var paid = lines.Where(line => Find(line).Open == line.Amount).Select(Find).ToList();
            if (paid.Count > 0)
            {
                parts.Add((paid.Count == 1 ? "quita " : "quita as contas ") + Join([.. paid.Select(Payables.Describe)]));
            }

            parts.AddRange(lines
                .Where(line => Find(line).Open > line.Amount)
                .Select(line => $"paga {BrazilianFormat.Money(line.Amount)} de {Payables.Describe(Find(line))}"));
            var text = Join(parts);
            text = char.ToUpper(text[0], MeasurementText.Culture) + text[1..] + ".";
            var remaining = Total - Amount.Value;
            return remaining > 0 ? $"{text} Fica faltando {BrazilianFormat.Money(remaining)}." : text;
        }
    }

    protected override bool IsPresentation(string? propertyName) => propertyName is nameof(AllocationText) or nameof(IsCash) or nameof(CashNote);

    protected override Task<OperationResult<IReadOnlyList<Payable>>> SubmitAsync()
    {
        if (Amount is not > 0)
        {
            return Task.FromResult(Operation.Failure<IReadOnlyList<Payable>>("payable.payment.amount", "Informe quanto foi pago."));
        }

        if (Amount > Total)
        {
            return Task.FromResult(Operation.Failure<IReadOnlyList<Payable>>("payable.payment.range", $"O valor passa do que está em aberto ({TotalText})."));
        }

        if (PaidOn is not { } day)
        {
            return Task.FromResult(Operation.Failure<IReadOnlyList<Payable>>("payable.payment.date", "Informe o dia do pagamento."));
        }

        return _payables.PayAsync(new PaymentDraft
        {
            BatchId = _batchId,
            Lines = Payables.Allocate(Rows.Select(row => row.Item), Amount.Value),
            PaidOn = day,
            Method = Method.Value,
            FromCashRegister = IsCash && IsCashOpen && FromCashRegister,
            Notes = Notes,
        });
    }

    [RelayCommand]
    private void PayAll() => Amount = Total;

    private static string Join(List<string> parts) =>
        parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " e " + parts[^1];

    private Payable Find(PayableLine line) => Rows.First(row => row.Item.Id == line.PayableId).Item;
}

/// <summary>Pagamento de uma conta, como aparece na escolha do estorno.</summary>
public sealed record PayablePaymentChoice(PayablePayment Payment)
{
    public string Name => $"{BrazilianFormat.Date(Payment.PaidOn)} · {BrazilianFormat.Money(Payment.Amount)} em {Payment.Method.ToDisplayName()}"
        + (Payment.CameFromCashRegister ? " · saiu do caixa" : string.Empty)
        + (Payment.RegisteredBy.Length > 0 ? $" · {Payment.RegisteredBy}" : string.Empty);

    public override string ToString() => Name;
}

/// <summary>
/// Estorno de um pagamento lançado por engano. O registro continua, marcado como estornado, e a conta volta a ficar em aberto. Um pagamento
/// que saiu do caixa não volta sozinho para a gaveta: o operador lança um reforço, se o dinheiro voltou.
/// </summary>
public sealed partial class ReversePayableDialogViewModel : EditorDialogViewModel<PayablePayment>
{
    private readonly IPayableService _payables;

    public ReversePayableDialogViewModel(Payable payable, IPayableService payables, DialogService dialogs)
        : base(dialogs)
    {
        ArgumentNullException.ThrowIfNull(payable);
        _payables = payables;
        Payable = payable;
        Payments = [.. payable.Payments.Where(payment => payment.IsActive).OrderByDescending(payment => payment.RegisteredAtUtc).Select(payment => new PayablePaymentChoice(payment))];
        Selected = Payments.Count > 0 ? Payments[0] : null;
        TrackChanges();
    }

    public override string Title => "Estornar pagamento";

    public override double Width => 560;

    public Payable Payable { get; }

    public string Heading => Payable.SupplierName.Length > 0 ? $"{Payables.Describe(Payable)} · {Payable.SupplierName}" : Payables.Describe(Payable);

    public IReadOnlyList<PayablePaymentChoice> Payments { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CashNote))]
    public partial PayablePaymentChoice? Selected { get; set; }

    [ObservableProperty]
    public partial string Reason { get; set; } = string.Empty;

    public string CashNote => Selected?.Payment.CameFromCashRegister == true
        ? "Este pagamento saiu da gaveta do caixa. O estorno não devolve o dinheiro ao caixa: se ele voltou para a gaveta, lance um reforço no Caixa."
        : string.Empty;

    protected override bool IsPresentation(string? propertyName) => propertyName == nameof(CashNote);

    protected override async Task<OperationResult<PayablePayment>> SubmitAsync()
    {
        if (Selected is not { } choice)
        {
            return Operation.Failure<PayablePayment>("payable.reverse.missing", "Esta conta não tem pagamento para estornar.");
        }

        var result = await _payables.ReverseAsync(choice.Payment.BatchId, Reason);
        return result.Succeeded ? Operation.Success(choice.Payment) : Operation.Failure<PayablePayment>(result.Issues);
    }
}

/// <summary>Cancelamento de uma conta lançada por engano ou que não vai mais ser paga. Ela continua na lista, marcada como cancelada.</summary>
public sealed partial class CancelPayableDialogViewModel : EditorDialogViewModel<bool>
{
    private readonly IPayableService _payables;

    public CancelPayableDialogViewModel(Payable payable, IPayableService payables, DialogService dialogs)
        : base(dialogs)
    {
        ArgumentNullException.ThrowIfNull(payable);
        _payables = payables;
        Payable = payable;
        TrackChanges();
    }

    public override string Title => "Cancelar conta";

    public override double Width => 520;

    public Payable Payable { get; }

    public string Heading => Payable.SupplierName.Length > 0 ? $"{Payables.Describe(Payable)} · {Payable.SupplierName}" : Payables.Describe(Payable);

    public string AmountText => $"{BrazilianFormat.Money(Payable.Amount)}, vence em {BrazilianFormat.Date(Payable.DueOn)}";

    public string InstallmentNote => Payable.IsInstallment
        ? "Só esta parcela é cancelada. As outras continuam em aberto e podem ser canceladas uma a uma."
        : string.Empty;

    [ObservableProperty]
    public partial string Reason { get; set; } = string.Empty;

    protected override async Task<OperationResult<bool>> SubmitAsync()
    {
        var result = await _payables.CancelAsync(Payable.Id, Reason);
        return result.Succeeded ? Operation.Success(true) : Operation.Failure<bool>(result.Issues);
    }
}
