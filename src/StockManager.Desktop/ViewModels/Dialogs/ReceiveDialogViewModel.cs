using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.Controls;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Parcela como aparece nas listas e no recebimento.</summary>
/// <param name="Item">Parcela.</param>
/// <param name="Today">Dia de hoje na loja, para contar o atraso.</param>
public sealed record ReceivableRow(Receivable Item, DateOnly Today)
{
    public string Sale => Item.Sale.NumberText;

    public string Customer => Item.Sale.CustomerName;

    public string Method => Item.Payment.Method.ToDisplayName();

    /// <summary>"2/3" no carnê; "Única" nas demais.</summary>
    public string Installment => Item.Payment.IsInstallment ? Item.Payment.InstallmentText : "Única";

    /// <summary>Forma e parcela, como "Carnê 2/3" ou "Fiado".</summary>
    public string Detail => Item.Payment.IsInstallment ? $"{Method} {Item.Payment.InstallmentText}" : Method;

    public string DueDate => BrazilianFormat.Date(Item.DueDate);

    public string Amount => BrazilianFormat.Money(Item.Amount);

    /// <summary>Valor antes de uma devolução abater parte dele.</summary>
    public string OriginalAmount => Item.Abated > 0 ? $"de {BrazilianFormat.Money(Item.Payment.Amount)}" : string.Empty;

    public string Received => Item.Received > 0 ? BrazilianFormat.Money(Item.Received) : "—";

    /// <summary>Dia do último pagamento, como na coluna "Data da baixa".</summary>
    public string LastPaidOn => Item.Payment.Receipts.Where(receipt => receipt.IsActive).MaxBy(receipt => receipt.RegisteredAtUtc) is { } last
        ? $"em {BrazilianFormat.Date(last.ReceivedOn)}"
        : string.Empty;

    public string Open => BrazilianFormat.Money(Item.Open);

    public string Status => Item.Status.ToDisplayName();

    public BadgeTone Tone => Item.Status switch
    {
        ReceivableStatus.Overdue => BadgeTone.Danger,
        ReceivableStatus.Partial => BadgeTone.Warning,
        ReceivableStatus.OnTime => BadgeTone.Info,
        ReceivableStatus.Received => BadgeTone.Success,
        _ => BadgeTone.Neutral,
    };

    /// <summary>Dias de atraso das vencidas.</summary>
    public string Late => (Today.DayNumber - Item.DueDate.DayNumber) switch
    {
        _ when !Item.IsOverdue => string.Empty,
        1 => "1 dia de atraso",
        var days => $"{days} dias de atraso",
    };

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"Venda {Sale}, parcela {Installment}, {Customer}, vence {DueDate}, falta {Open}, {Status}";
}

/// <summary>
/// Pagamento de parcelas: quanto o cliente pagou, quando e como. O valor é distribuído das parcelas que vencem antes às que vencem
/// depois; o que não quita uma parcela fica nela como pagamento parcial.
/// </summary>
public sealed partial class ReceiveDialogViewModel : EditorDialogViewModel<ReceiptBatch>
{
    private readonly IReceivableService _receivables;
    private readonly Guid _batchId = Guid.NewGuid();

    public ReceiveDialogViewModel(
        IReadOnlyList<Receivable> chosen, IReadOnlyList<PaymentMethod> methods, IReceivableService receivables, DateOnly today, DialogService dialogs)
        : base(dialogs)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        ArgumentNullException.ThrowIfNull(methods);
        _receivables = receivables;
        Rows = [.. chosen.Where(item => item.IsOpen).OrderBy(item => item.DueDate).ThenBy(item => item.Sale.Number).Select(item => new ReceivableRow(item, today))];

        // Dinheiro primeiro: é como a maioria paga a parcela no balcão.
        Methods =
        [
            .. methods.Where(method => method.CanSettleInstallments())
                .OrderBy(method => method == PaymentMethod.Cash ? 0 : 1)
                .ThenBy(method => method)
                .Select(method => new Choice<PaymentMethod>(method, method.ToDisplayName())),
        ];
        if (Methods.Count == 0)
        {
            Methods = [new Choice<PaymentMethod>(PaymentMethod.Cash, PaymentMethod.Cash.ToDisplayName())];
        }

        Method = Methods[0];
        ReceivedOn = today;
        Amount = Total;
        TrackChanges();
    }

    public override string Title => Rows.Select(row => row.Customer).Distinct().Count() == 1 ? $"Receber de {Rows[0].Customer}" : "Receber parcelas";

    public override double Width => 640;

    public IReadOnlyList<ReceivableRow> Rows { get; }

    public IReadOnlyList<Choice<PaymentMethod>> Methods { get; }

    public decimal Total => Rows.Sum(row => row.Item.Open);

    public string TotalText => BrazilianFormat.Money(Total);

    public string CountText => Rows.Count == 1 ? "1 parcela" : $"{Rows.Count} parcelas";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AllocationText))]
    public partial decimal? Amount { get; set; }

    [ObservableProperty]
    public partial DateOnly? ReceivedOn { get; set; }

    [ObservableProperty]
    public partial Choice<PaymentMethod> Method { get; set; }

    [ObservableProperty]
    public partial string Notes { get; set; } = string.Empty;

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

            var lines = Receivables.Allocate(Rows.Select(row => row.Item), Amount.Value);
            var paid = lines.Where(line => Find(line).Open == line.Amount).Select(Find).ToList();
            var installments = paid.Where(item => item.Payment.IsInstallment).Select(Describe).ToList();
            var parts = new List<string>();
            if (installments.Count > 0)
            {
                parts.Add((installments.Count == 1 ? "quita a parcela " : "quita as parcelas ") + Join(installments));
            }

            parts.AddRange(paid.Where(item => !item.Payment.IsInstallment).Select(item => $"quita o que faltava da venda {item.Sale.NumberText}"));
            parts.AddRange(lines
                .Where(line => Find(line).Open > line.Amount)
                .Select(line => Find(line) is { Payment.IsInstallment: true } item
                    ? $"paga {BrazilianFormat.Money(line.Amount)} da parcela {Describe(item)}"
                    : $"paga {BrazilianFormat.Money(line.Amount)} da venda {Find(line).Sale.NumberText}"));
            var text = Join(parts);
            text = char.ToUpper(text[0], MeasurementText.Culture) + text[1..] + ".";
            var remaining = Total - Amount.Value;
            return remaining > 0 ? $"{text} Fica faltando {BrazilianFormat.Money(remaining)}." : text;
        }
    }

    protected override Task<OperationResult<ReceiptBatch>> SubmitAsync()
    {
        if (Amount is not > 0)
        {
            return Task.FromResult(Operation.Failure<ReceiptBatch>("receipt.amount", "Informe quanto o cliente pagou."));
        }

        if (Amount > Total)
        {
            return Task.FromResult(Operation.Failure<ReceiptBatch>("receipt.range", $"O valor passa do que está em aberto ({TotalText})."));
        }

        if (ReceivedOn is not { } day)
        {
            return Task.FromResult(Operation.Failure<ReceiptBatch>("receipt.date", "Informe o dia em que o cliente pagou."));
        }

        var draft = new ReceiptDraft
        {
            BatchId = _batchId,
            Lines = Receivables.Allocate(Rows.Select(row => row.Item), Amount.Value),
            ReceivedOn = day,
            Method = Method.Value,
            Notes = Notes,
        };
        return _receivables.ReceiveAsync(draft);
    }

    [RelayCommand]
    private void ReceiveAll() => Amount = Total;

    /// <summary>Parcela como "2/3" quando todas são da mesma venda, ou "2/3 da venda 000012" quando há mais de uma.</summary>
    private string Describe(Receivable item) => Rows.Select(row => row.Item.Sale.Id).Distinct().Count() == 1
        ? item.Payment.InstallmentText
        : $"{item.Payment.InstallmentText} da venda {item.Sale.NumberText}";

    private static string Join(List<string> parts) =>
        parts.Count == 1 ? parts[0] : string.Join(", ", parts.Take(parts.Count - 1)) + " e " + parts[^1];

    private Receivable Find(ReceiptLine line) => Rows.First(row => row.Item.Payment.Id == line.PaymentId).Item;
}

/// <summary>Recebimento de uma parcela, como aparece na escolha do estorno.</summary>
public sealed record ReceiptChoice(PaymentReceipt Receipt)
{
    public string Name => $"{BrazilianFormat.Date(Receipt.ReceivedOn)} · {BrazilianFormat.Money(Receipt.Amount)} em {Receipt.Method.ToDisplayName()}"
        + (Receipt.RegisteredBy.Length > 0 ? $" · {Receipt.RegisteredBy}" : string.Empty);

    public override string ToString() => Name;
}

/// <summary>Estorno de um recebimento lançado por engano. O registro continua, marcado como estornado, e a parcela volta a ficar em aberto.</summary>
public sealed partial class ReverseReceiptDialogViewModel : EditorDialogViewModel<bool>
{
    private readonly IReceivableService _receivables;

    public ReverseReceiptDialogViewModel(Receivable item, IReceivableService receivables, DialogService dialogs)
        : base(dialogs)
    {
        ArgumentNullException.ThrowIfNull(item);
        _receivables = receivables;
        Item = item;
        Receipts = [.. item.Payment.Receipts.Where(receipt => receipt.IsActive).OrderByDescending(receipt => receipt.RegisteredAtUtc).Select(receipt => new ReceiptChoice(receipt))];
        Selected = Receipts.Count > 0 ? Receipts[0] : null;
        TrackChanges();
    }

    public override string Title => "Estornar recebimento";

    public override double Width => 560;

    public Receivable Item { get; }

    public string Heading => (Item.Payment.IsInstallment ? $"Parcela {Receivables.Describe(Item)}" : $"Venda {Item.Sale.NumberText}") + $" · {Item.Sale.CustomerName}";

    public IReadOnlyList<ReceiptChoice> Receipts { get; }

    [ObservableProperty]
    public partial ReceiptChoice? Selected { get; set; }

    [ObservableProperty]
    public partial string Reason { get; set; } = string.Empty;

    protected override async Task<OperationResult<bool>> SubmitAsync()
    {
        if (Selected is not { } choice)
        {
            return Operation.Failure<bool>("receipt.missing", "Esta parcela não tem recebimento para estornar.");
        }

        var result = await _receivables.ReverseAsync(choice.Receipt.BatchId, Reason);
        return result.Succeeded ? Operation.Success(true) : Operation.Failure<bool>(result.Issues);
    }
}
