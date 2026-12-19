using CommunityToolkit.Mvvm.ComponentModel;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Abertura do caixa: o troco que está na gaveta e de onde ele veio.</summary>
public sealed partial class CashOpenDialogViewModel : EditorDialogViewModel<CashSession>
{
    private readonly ICashService _cash;

    public CashOpenDialogViewModel(CashSession? lastClosed, ICashService cash, DialogService dialogs)
        : base(dialogs)
    {
        _cash = cash;
        var left = lastClosed?.LeftInDrawer ?? 0;
        Amount = left;
        Source = left > 0 ? CashSession.LeftoverSource : Sources[1];
        LastText = lastClosed is { ClosedAtUtc: { } closedAt }
            ? $"O caixa {lastClosed.NumberText} foi fechado em {SaleText.Moment(closedAt)} por {lastClosed.ClosedBy}.\nFicaram {BrazilianFormat.Money(left)} na gaveta."
            : string.Empty;
        TrackChanges();
    }

    public override string Title => "Abrir o caixa";

    public override double Width => 520;

    /// <summary>Origens mais comuns do troco inicial; o operador pode escrever outra.</summary>
    public static IReadOnlyList<string> Sources { get; } =
        [CashSession.LeftoverSource, "Dinheiro do proprietário", "Retirado do cofre", "Troco trazido do banco"];

    /// <summary>Como ficou o último caixa, para conferir com a gaveta.</summary>
    public string LastText { get; }

    [ObservableProperty]
    public partial decimal? Amount { get; set; }

    [ObservableProperty]
    public partial string Source { get; set; }

    [ObservableProperty]
    public partial string Notes { get; set; } = string.Empty;

    protected override Task<OperationResult<CashSession>> SubmitAsync() => _cash.OpenAsync(Amount ?? 0, Source, Notes);
}

/// <summary>Reforço, sangria ou despesa no caixa aberto.</summary>
public sealed partial class CashEntryDialogViewModel : EditorDialogViewModel<CashSession>
{
    private readonly ICashService _cash;
    private readonly decimal _expected;

    public CashEntryDialogViewModel(CashEntryKind kind, decimal expected, ICashService cash, DialogService dialogs)
        : base(dialogs)
    {
        _cash = cash;
        _expected = expected;
        Kind = Kinds.Single(choice => choice.Value == kind);
        TrackChanges();
    }

    public override string Title => "Lançar no caixa";

    public override double Width => 520;

    public static IReadOnlyList<Choice<CashEntryKind>> Kinds { get; } =
    [
        new(CashEntryKind.Addition, "Reforço", "Dinheiro colocado na gaveta, como troco trazido do banco"),
        new(CashEntryKind.Withdrawal, "Sangria", "Dinheiro retirado da gaveta para guardar ou depositar"),
        new(CashEntryKind.Expense, "Despesa", "Conta paga com o dinheiro da gaveta"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Explanation), nameof(Suggestions), nameof(DescriptionLabel), nameof(Warning))]
    public partial Choice<CashEntryKind> Kind { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Warning))]
    public partial decimal? Amount { get; set; }

    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    public string Explanation => Kind.Description;

    public string DescriptionLabel => Kind.Value == CashEntryKind.Expense ? "Com o que foi a despesa" : "Descrição";

    public IReadOnlyList<string> Suggestions => Kind.Value switch
    {
        CashEntryKind.Addition => ["Troco trazido do banco", "Dinheiro do proprietário", "Retirado do cofre"],
        CashEntryKind.Withdrawal => ["Depósito no banco", "Guardado no cofre", "Retirada do proprietário"],
        _ => ["Lanche", "Material de limpeza", "Frete ou entrega", "Material de escritório", "Manutenção"],
    };

    public string ExpectedText => $"Na gaveta deveria haver {BrazilianFormat.Money(_expected)}.";

    /// <summary>A saída passa do dinheiro que deveria estar na gaveta: não impede, mas avisa.</summary>
    public string Warning => Kind.Value != CashEntryKind.Addition && Amount > _expected
        ? "O valor passa do dinheiro que deveria estar na gaveta. Confira se todas as vendas em dinheiro foram registradas."
        : string.Empty;

    protected override Task<OperationResult<CashSession>> SubmitAsync() => _cash.AddEntryAsync(Kind.Value, Amount ?? 0, Description);
}

/// <summary>Fechamento do caixa: a contagem da gaveta, a diferença e o que fica para o próximo caixa.</summary>
public sealed partial class CashCloseDialogViewModel : EditorDialogViewModel<CashSession>
{
    private readonly ICashService _cash;
    private bool _isLeftTyped;
    private bool _isSetting;

    public CashCloseDialogViewModel(CashSession session, CashSummary summary, ICashService cash, DialogService dialogs)
        : base(dialogs)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(summary);
        _cash = cash;
        Session = session;
        Summary = summary;
        TrackChanges();
    }

    public override string Title => $"Fechar o caixa {Session.NumberText}";

    public override double Width => 600;

    public CashSession Session { get; }

    public CashSummary Summary { get; }

    public string OpenedText => $"Aberto em {SaleText.Moment(Session.OpenedAtUtc)} por {Session.OpenedBy}";

    public string OpeningText => BrazilianFormat.Money(Summary.Opening);

    public string CashSalesText => BrazilianFormat.Money(Summary.CashSales);

    public string CashReceiptsText => BrazilianFormat.Money(Summary.CashReceipts);

    public string AdditionsText => BrazilianFormat.Money(Summary.Additions);

    public string WithdrawalsText => BrazilianFormat.Money(Summary.Withdrawals);

    public string ExpensesText => BrazilianFormat.Money(Summary.Expenses);

    public string ExpectedText => BrazilianFormat.Money(Summary.Expected);

    public string OtherMethodsText => string.Join(
        " · ",
        Summary.Methods.Where(method => method.Method != PaymentMethod.Cash).Select(method => $"{method.Method.ToDisplayName()} {BrazilianFormat.Money(method.Total)}"));

    /// <summary>Dinheiro contado na gaveta.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DifferenceText), nameof(WithdrawText), nameof(DifferenceTone))]
    public partial decimal? Counted { get; set; }

    /// <summary>O que fica na gaveta para o próximo caixa.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WithdrawText))]
    public partial decimal? LeftInDrawer { get; set; }

    [ObservableProperty]
    public partial string Notes { get; set; } = string.Empty;

    /// <summary>"Confere", "Sobra de R$ 5,00" ou "Falta R$ 3,00".</summary>
    public string DifferenceText => Counted is not { } counted
        ? "Conte o dinheiro da gaveta e informe o total."
        : (counted - Summary.Expected) switch
        {
            0 => "Confere com o esperado.",
            > 0 and var over => $"Sobra de {BrazilianFormat.Money(over)}. Explique nas observações, se souber o motivo.",
            var missing => $"Falta {BrazilianFormat.Money(-missing)}. Explique nas observações, se souber o motivo.",
        };

    public LabelStudio.Presentation.Controls.NoticeTone DifferenceTone => Counted is { } counted && counted != Summary.Expected
        ? LabelStudio.Presentation.Controls.NoticeTone.Warning
        : LabelStudio.Presentation.Controls.NoticeTone.Info;

    public string WithdrawText => Counted is { } counted && LeftInDrawer is { } left && left <= counted
        ? $"Retire {BrazilianFormat.Money(counted - left)} da gaveta para guardar ou depositar."
        : string.Empty;

    protected override Task<OperationResult<CashSession>> SubmitAsync()
    {
        if (Counted is not { } counted)
        {
            return Task.FromResult(Operation.Failure<CashSession>("cash.closing.counted", "Informe quanto dinheiro foi contado na gaveta."));
        }

        return _cash.CloseAsync(counted, LeftInDrawer ?? 0, Notes);
    }

    partial void OnCountedChanged(decimal? value)
    {
        if (_isLeftTyped)
        {
            return;
        }

        // Sugere deixar o mesmo troco com que o caixa abriu, se houver dinheiro para isso.
        _isSetting = true;
        LeftInDrawer = value is { } counted ? Math.Min(counted, Summary.Opening) : null;
        _isSetting = false;
    }

    partial void OnLeftInDrawerChanged(decimal? value) => _isLeftTyped |= !_isSetting;
}
