using LabelStudio.Application.DTOs;
using StockManager.Desktop.ViewModels;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Interface;

/// <summary>Períodos dos filtros de data: os que olham para trás e os de vencimento, que olham para a frente.</summary>
public sealed class PeriodFilterTests
{
    // Segunda-feira, 14 de dezembro de 2026.
    private readonly FixedClock _clock = new();

    [Fact]
    public void Vencimentos_oferecem_os_proximos_dias_contando_hoje()
    {
        var due = new PeriodFilter(_clock, PeriodKind.All, isDue: true);
        Assert.Equal(
            ["Todo o período", "Hoje", "Próximos 7 dias", "Próximos 30 dias", "Este mês", "Próximo mês", "Mês passado", "Este ano", "Escolher datas"],
            due.Choices.Select(option => option.Name));

        due.Choose(PeriodKind.Next7Days);
        Assert.Equal(new DateRange(new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 20)), due.Range);
        Assert.True(due.IsChanged);
        due.Choose(PeriodKind.Next30Days);
        Assert.Equal(new DateRange(new DateOnly(2026, 12, 14), new DateOnly(2027, 1, 12)), due.Range);
        due.Choose(PeriodKind.NextMonth);
        Assert.Equal(new DateRange(new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31)), due.Range);

        due.Reset();
        Assert.Equal((new DateRange(), false), (due.Range, due.IsChanged));
    }

    [Fact]
    public void Filtros_de_datas_passadas_nao_oferecem_os_proximos_dias()
    {
        var past = new PeriodFilter(_clock, PeriodKind.Last30Days);
        Assert.DoesNotContain(past.Choices, option => option.Value is PeriodKind.Next7Days or PeriodKind.Next30Days or PeriodKind.NextMonth);
        Assert.Equal(new DateRange(new DateOnly(2026, 11, 15), new DateOnly(2026, 12, 14)), past.Range);
        Assert.False(past.IsChanged);
    }
}
