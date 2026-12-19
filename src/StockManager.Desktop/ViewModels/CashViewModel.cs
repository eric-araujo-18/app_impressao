using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.Controls;
using StockManager.Desktop.Services;
using StockManager.Desktop.ViewModels.Dialogs;

namespace StockManager.Desktop.ViewModels;

/// <summary>Acontecimento do caixa aberto: a abertura, um reforço, uma sangria ou uma despesa.</summary>
/// <param name="Time">Hora local.</param>
/// <param name="Kind">Tipo, como "Sangria".</param>
/// <param name="Description">O que foi.</param>
/// <param name="Amount">Valor com o sinal do efeito na gaveta.</param>
/// <param name="User">Quem lançou.</param>
/// <param name="Tone">Cor do tipo.</param>
public sealed record CashEventRow(string Time, string Kind, string Description, string Amount, string User, BadgeTone Tone)
{
    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"{Time}, {Kind}, {Description}, {Amount}";
}

/// <summary>Forma de pagamento e o que entrou por ela no caixa aberto.</summary>
public sealed record CashMethodRow(string Method, string AtSales, string Receipts, string Total)
{
    public override string ToString() => $"{Method}, {Total}";
}

/// <summary>Caixa já fechado, como aparece no histórico.</summary>
public sealed record CashSessionRow(CashSession Session)
{
    public string Number => Session.NumberText;

    public string Opened => SaleText.Moment(Session.OpenedAtUtc);

    public string OpenedBy => Session.OpenedBy;

    public string Closed => Session.ClosedAtUtc is { } closedAt ? SaleText.Moment(closedAt) : "Aberto";

    public string Opening => BrazilianFormat.Money(Session.OpeningAmount);

    public string Expected => BrazilianFormat.Money(Session.ExpectedAmount);

    public string Counted => BrazilianFormat.Money(Session.CountedAmount);

    public string Difference => Session.Difference switch
    {
        null => "—",
        0 => "Confere",
        > 0 and var over => $"Sobra {BrazilianFormat.Money(over)}",
        var missing => $"Falta {BrazilianFormat.Money(-missing)}",
    };

    public BadgeTone Tone => Session.Difference switch
    {
        null => BadgeTone.Info,
        0 => BadgeTone.Success,
        _ => BadgeTone.Warning,
    };

    public override string ToString() => $"Caixa {Number}, {Opened}, {Difference}";
}

/// <summary>
/// Caixa da loja: abertura com o troco, reforços, sangrias e despesas, o que entrou por forma de pagamento e o fechamento com a contagem
/// da gaveta. As vendas e os recebimentos entram sozinhos.
/// </summary>
public sealed partial class CashViewModel(ICashService cash, FinancePrinter printer, PageServices services) : StorePageViewModel(services)
{
    private const int HistorySize = 30;

    private CashState _state = new(null, null, null);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsClosed))]
    [NotifyCanExecuteChangedFor(nameof(OpenCashCommand), nameof(AddEntryCommand), nameof(CloseCashCommand), nameof(PrintSummaryCommand))]
    public partial bool IsOpen { get; private set; }

    public bool IsClosed => !IsOpen;

    [ObservableProperty]
    public partial string StatusText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string OpeningText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string CashInText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string CashOutText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ExpectedText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string SalesText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string ReceivedText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string DeferredText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string RefundsText { get; private set; } = string.Empty;

    /// <summary>Como ficou o último caixa, mostrado enquanto o caixa está fechado.</summary>
    [ObservableProperty]
    public partial string LastClosedText { get; private set; } = string.Empty;

    public ObservableCollection<CashEventRow> Events { get; } = [];

    public ObservableCollection<CashMethodRow> Methods { get; } = [];

    public ObservableCollection<CashSessionRow> History { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PrintSessionCommand))]
    public partial CashSessionRow? SelectedSession { get; set; }

    public bool HasHistory => History.Count > 0;

    private bool HasSelectedSession => SelectedSession is not null;

    protected override async Task LoadAsync()
    {
        _state = await cash.GetStateAsync();
        var history = await cash.GetHistoryAsync(new PageRequest(0, HistorySize));
        IsOpen = _state.IsOpen;
        ShowSummary(_state.Open, _state.Summary);
        LastClosedText = _state.LastClosed is { ClosedAtUtc: { } closedAt } last
            ? $"O último caixa ({last.NumberText}) foi fechado em {SaleText.Moment(closedAt)} por {last.ClosedBy}. Ficaram {BrazilianFormat.Money(last.LeftInDrawer)} na gaveta."
            : "Nenhum caixa foi aberto ainda. Abra o caixa no começo do dia, com o troco que está na gaveta.";
        var selected = SelectedSession?.Session.Id;
        History.Clear();
        foreach (var session in history.Items.Where(session => !session.IsOpen))
        {
            History.Add(new CashSessionRow(session));
        }

        SelectedSession = History.FirstOrDefault(row => row.Session.Id == selected);
        OnPropertyChanged(nameof(HasHistory));
    }

    private void ShowSummary(CashSession? session, CashSummary? summary)
    {
        Events.Clear();
        Methods.Clear();
        if (session is null || summary is null)
        {
            StatusText = "Caixa fechado";
            OpeningText = CashInText = CashOutText = ExpectedText = SalesText = ReceivedText = DeferredText = RefundsText = string.Empty;
            return;
        }

        StatusText = $"Caixa {session.NumberText} aberto em {SaleText.Moment(session.OpenedAtUtc)} por {session.OpenedBy}";
        OpeningText = BrazilianFormat.Money(summary.Opening);
        CashInText = BrazilianFormat.Money(summary.CashSales + summary.CashReceipts + summary.Additions);
        CashOutText = BrazilianFormat.Money(summary.Withdrawals + summary.Expenses);
        ExpectedText = BrazilianFormat.Money(summary.Expected);
        SalesText = summary.SalesCount == 1 ? $"1 venda, {BrazilianFormat.Money(summary.SalesTotal)}" : $"{summary.SalesCount} vendas, {BrazilianFormat.Money(summary.SalesTotal)}";
        ReceivedText = BrazilianFormat.Money(summary.Received);
        DeferredText = BrazilianFormat.Money(summary.Deferred);
        RefundsText = summary.Refunds > 0 ? BrazilianFormat.Money(summary.Refunds) : string.Empty;
        Events.Add(new CashEventRow(
            Time(session.OpenedAtUtc),
            "Abertura",
            session.OpeningSource.Length > 0 ? session.OpeningSource : "Troco inicial",
            BrazilianFormat.Money(session.OpeningAmount),
            session.OpenedBy,
            BadgeTone.Info));
        foreach (var entry in session.Entries)
        {
            Events.Add(new CashEventRow(
                Time(entry.OccurredAtUtc),
                entry.Kind.ToDisplayName(),
                entry.Description.Length > 0 ? entry.Description : "—",
                (entry.Kind == CashEntryKind.Addition ? "+ " : "− ") + BrazilianFormat.Money(entry.Amount),
                entry.RegisteredBy,
                entry.Kind == CashEntryKind.Addition ? BadgeTone.Success : BadgeTone.Warning));
        }

        foreach (var method in summary.Methods)
        {
            Methods.Add(new CashMethodRow(
                method.Method.ToDisplayName(), BrazilianFormat.Money(method.AtSales), BrazilianFormat.Money(method.Receipts), BrazilianFormat.Money(method.Total)));
        }
    }

    private static string Time(DateTime utc) => SaleText.Moment(utc)[11..];

    [RelayCommand(CanExecute = nameof(IsClosed))]
    private async Task OpenCashAsync() =>
        await Services.Guard.RunAsync(AccessRight.OperateCashRegister, "abrir o caixa", async () =>
        {
            if (await Services.Dialogs.ShowAsync(new CashOpenDialogViewModel(_state.LastClosed, cash, Services.Dialogs)) is { } session)
            {
                Services.Notifications.ShowSuccess($"Caixa aberto com {BrazilianFormat.Money(session.OpeningAmount)} de troco.");
            }
        });

    [RelayCommand(CanExecute = nameof(IsOpen))]
    private async Task AddEntryAsync(CashEntryKind kind) =>
        await Services.Guard.RunAsync(AccessRight.OperateCashRegister, "lançar no caixa", async () =>
        {
            var expected = _state.Summary?.Expected ?? 0;
            if (await Services.Dialogs.ShowAsync(new CashEntryDialogViewModel(kind, expected, cash, Services.Dialogs)) is not null)
            {
                Services.Notifications.ShowSuccess("Lançamento registrado no caixa.");
            }
        });

    [RelayCommand(CanExecute = nameof(IsOpen))]
    private async Task CloseCashAsync() =>
        await Services.Guard.RunAsync(AccessRight.OperateCashRegister, "fechar o caixa", async () =>
        {
            // O resumo é refeito na hora: pode ter havido vendas desde que a tela foi aberta.
            var state = await cash.GetStateAsync();
            if (state is not { Open: { } open, Summary: { } summary })
            {
                Services.Notifications.ShowInfo("O caixa já foi fechado, talvez em outro computador.");
                Refresh();
                return;
            }

            if (await Services.Dialogs.ShowAsync(new CashCloseDialogViewModel(open, summary, cash, Services.Dialogs)) is { } closed)
            {
                Services.Notifications.ShowSuccess(
                    $"Caixa {closed.NumberText} fechado. {CashSessionRowText(closed)}",
                    "Imprimir resumo",
                    () => _ = PrintAsync(closed));
            }
        });

    [RelayCommand(CanExecute = nameof(IsOpen))]
    private async Task PrintSummaryAsync()
    {
        if (await cash.GetStateAsync() is { Open: { } open, Summary: { } summary })
        {
            printer.PrintCashSummary(open, summary);
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelectedSession))]
    private async Task PrintSessionAsync() => await PrintAsync(SelectedSession!.Session);

    private async Task PrintAsync(CashSession session)
    {
        var current = await cash.FindAsync(session.Id) ?? session;
        printer.PrintCashSummary(current, await cash.SummarizeAsync(current));
    }

    private static string CashSessionRowText(CashSession session) => new CashSessionRow(session).Difference switch
    {
        "Confere" => "A contagem confere.",
        var difference => difference + ".",
    };
}
