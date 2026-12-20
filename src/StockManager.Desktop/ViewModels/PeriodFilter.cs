using CommunityToolkit.Mvvm.ComponentModel;
using LabelStudio.Application.DTOs;

namespace StockManager.Desktop.ViewModels;

/// <summary>Períodos oferecidos nos filtros.</summary>
public enum PeriodKind
{
    All,
    Today,
    Yesterday,
    Last7Days,
    Last30Days,
    ThisMonth,
    LastMonth,
    ThisYear,
    Custom,
    Next7Days,
    Next30Days,
    NextMonth,
}

/// <summary>Filtro por período, com atalhos para os mais usados e datas livres. Os dias são os do calendário local.</summary>
public sealed partial class PeriodFilter : ObservableObject
{
    private static readonly IReadOnlyList<Choice<PeriodKind>> AllOptions =
    [
        new(PeriodKind.All, "Todo o período"),
        new(PeriodKind.Today, "Hoje"),
        new(PeriodKind.Yesterday, "Ontem"),
        new(PeriodKind.Last7Days, "Últimos 7 dias"),
        new(PeriodKind.Last30Days, "Últimos 30 dias"),
        new(PeriodKind.ThisMonth, "Este mês"),
        new(PeriodKind.LastMonth, "Mês passado"),
        new(PeriodKind.ThisYear, "Este ano"),
        new(PeriodKind.Custom, "Escolher datas"),
    ];

    /// <summary>Para vencimentos: o que vem pela frente aparece primeiro.</summary>
    private static readonly IReadOnlyList<Choice<PeriodKind>> DueOptions =
    [
        new(PeriodKind.All, "Todo o período"),
        new(PeriodKind.Today, "Hoje"),
        new(PeriodKind.Next7Days, "Próximos 7 dias"),
        new(PeriodKind.Next30Days, "Próximos 30 dias"),
        new(PeriodKind.ThisMonth, "Este mês"),
        new(PeriodKind.NextMonth, "Próximo mês"),
        new(PeriodKind.LastMonth, "Mês passado"),
        new(PeriodKind.ThisYear, "Este ano"),
        new(PeriodKind.Custom, "Escolher datas"),
    ];

    private readonly TimeProvider _clock;
    private readonly PeriodKind _initial;

    /// <param name="clock">Relógio da loja.</param>
    /// <param name="initial">Período ao abrir a tela.</param>
    /// <param name="isDue">Verdadeiro nos filtros de vencimento, que oferecem os próximos dias.</param>
    public PeriodFilter(TimeProvider clock, PeriodKind initial, bool isDue = false)
    {
        _clock = clock;
        _initial = initial;
        Choices = isDue ? DueOptions : AllOptions;
        Option = Choices.Single(option => option.Value == initial);
    }

    /// <summary>O período mudou; não dispara enquanto faltam as duas datas de um período livre.</summary>
    public event EventHandler? Changed;

    /// <summary>Períodos dos filtros de datas passadas.</summary>
    public static IReadOnlyList<Choice<PeriodKind>> Options => AllOptions;

    /// <summary>Períodos oferecidos por este filtro.</summary>
    public IReadOnlyList<Choice<PeriodKind>> Choices { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustom))]
    public partial Choice<PeriodKind> Option { get; set; }

    [ObservableProperty]
    public partial DateOnly? From { get; set; }

    [ObservableProperty]
    public partial DateOnly? To { get; set; }

    public bool IsCustom => Option.Value == PeriodKind.Custom;

    /// <summary>Verdadeiro quando o período não é o que a tela mostra ao abrir.</summary>
    public bool IsChanged => Option.Value != _initial;

    public DateRange Range
    {
        get
        {
            var today = DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);
            return Option.Value switch
            {
                PeriodKind.Today => DateRange.Day(today),
                PeriodKind.Yesterday => DateRange.Day(today.AddDays(-1)),
                PeriodKind.Last7Days => new DateRange(today.AddDays(-6), today),
                PeriodKind.Last30Days => new DateRange(today.AddDays(-29), today),
                PeriodKind.ThisMonth => DateRange.MonthOf(today),
                PeriodKind.LastMonth => DateRange.MonthOf(new DateOnly(today.Year, today.Month, 1).AddDays(-1)),
                PeriodKind.ThisYear => new DateRange(new DateOnly(today.Year, 1, 1), new DateOnly(today.Year, 12, 31)),
                PeriodKind.Next7Days => new DateRange(today, today.AddDays(6)),
                PeriodKind.Next30Days => new DateRange(today, today.AddDays(29)),
                PeriodKind.NextMonth => DateRange.MonthOf(new DateOnly(today.Year, today.Month, 1).AddMonths(1)),

                // Datas trocadas pelo usuário valem como se estivessem na ordem certa.
                PeriodKind.Custom when From > To => new DateRange(To, From),
                PeriodKind.Custom => new DateRange(From, To),
                _ => new DateRange(),
            };
        }
    }

    public void Reset() => Option = Choices.Single(option => option.Value == _initial);

    /// <summary>Escolhe um dos períodos oferecidos.</summary>
    public void Choose(PeriodKind kind) => Option = Choices.Single(option => option.Value == kind);

    partial void OnOptionChanging(Choice<PeriodKind> value)
    {
        // As datas livres partem do período que estava em uso.
        if (value?.Value == PeriodKind.Custom && Option is { Value: not PeriodKind.Custom })
        {
            (From, To) = (Range.From, Range.To);
        }
    }

    partial void OnOptionChanged(Choice<PeriodKind> value) => Changed?.Invoke(this, EventArgs.Empty);

    partial void OnFromChanged(DateOnly? value) => NotifyCustom();

    partial void OnToChanged(DateOnly? value) => NotifyCustom();

    private void NotifyCustom()
    {
        if (IsCustom)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
