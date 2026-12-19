using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Persistence;

/// <summary>Abertura, lançamentos e fechamento do caixa, com as vendas e recebimentos do período.</summary>
public sealed class CashTests : StoreTest
{
    private ICashService Cash => App.Get<ICashService>();

    private void Advance(int minutes) => Clock.Now = Clock.Now.AddMinutes(minutes);

    private async Task<CashSession> OpenAsync(decimal amount = 100, string source = "Cofre")
    {
        var result = await Cash.OpenAsync(amount, source, string.Empty, Token);
        Assert.True(result.Succeeded, result.ErrorMessage);
        return result.Value!;
    }

    [Fact]
    public async Task Caixa_soma_vendas_recebimentos_e_lancamentos_ate_o_fechamento()
    {
        var state = await Cash.GetStateAsync(Token);
        Assert.Equal((false, null, null), (state.IsOpen, state.Open, state.LastClosed));
        var product = await AddProductAsync("Camisa", 80);
        var customer = (await Customers.SaveAsync(new Customer { Name = "Maria Souza" }, Token)).Value!;

        // Vendida antes de abrir: não entra no caixa.
        var before = await SellAsync(CreateDraft((product, 1)) with
        {
            CustomerId = customer.Id,
            Payments = [new SalePayment { Method = PaymentMethod.StoreTab, Amount = 80 }],
        });
        Advance(10);
        var session = await OpenAsync();
        Assert.Equal((1L, "Cofre", 100m), (session.Number, session.OpeningSource, session.OpeningAmount));
        Assert.Equal("cash.open.repeated", (await Cash.OpenAsync(50, "Cofre", string.Empty, Token)).Issues[0].Code);

        Advance(10);
        await SellAsync(CreateDraft((product, 2)));
        await SellAsync(CreateDraft((product, 1)) with { Payments = [Paid(PaymentMethod.Pix, 80)] });
        var received = await App.Get<IReceivableService>().ReceiveAsync(
            new ReceiptDraft { Lines = [new LabelStudio.Domain.Services.ReceiptLine(before.Id, before.Payments[0].Id, 80)], ReceivedOn = new DateOnly(2026, 12, 14) },
            Token);
        Assert.True(received.Succeeded, received.ErrorMessage);
        Assert.True((await Cash.AddEntryAsync(CashEntryKind.Addition, 50, "Troco do banco", Token)).Succeeded);
        Assert.True((await Cash.AddEntryAsync(CashEntryKind.Withdrawal, 200, "Depósito", Token)).Succeeded);
        Assert.Equal("cash.entry.description", (await Cash.AddEntryAsync(CashEntryKind.Expense, 15, " ", Token)).Issues[0].Code);
        Assert.True((await Cash.AddEntryAsync(CashEntryKind.Expense, 15, "Lanche", Token)).Succeeded);

        state = await Cash.GetStateAsync(Token);
        var summary = state.Summary!;
        Assert.Equal((100m, 160m, 80m, 50m, 200m, 15m), (summary.Opening, summary.CashSales, summary.CashReceipts, summary.Additions, summary.Withdrawals, summary.Expenses));
        Assert.Equal(175m, summary.Expected);
        Assert.Equal((2, 240m, 320m), (summary.SalesCount, summary.SalesTotal, summary.Received));
        Assert.Equal([PaymentMethod.Cash, PaymentMethod.Pix], summary.Methods.Select(method => method.Method));
        Assert.Equal(3, state.Open!.Entries.Count);

        Advance(60);
        Assert.Equal("cash.closing.left", (await Cash.CloseAsync(170, 171, string.Empty, Token)).Issues[0].Code);
        var closed = await Cash.CloseAsync(170, 100, "Faltaram 5 reais", Token);
        Assert.True(closed.Succeeded, closed.ErrorMessage);
        Assert.Equal((175m, 170m, 100m, -5m), (closed.Value!.ExpectedAmount, closed.Value.CountedAmount, closed.Value.LeftInDrawer, closed.Value.Difference));

        state = await Cash.GetStateAsync(Token);
        Assert.Equal((false, session.Id), (state.IsOpen, state.LastClosed!.Id));
        Assert.Equal(CashService.ClosedCode, (await Cash.AddEntryAsync(CashEntryKind.Addition, 10, string.Empty, Token)).Issues[0].Code);
        Assert.Equal(CashService.ClosedCode, (await Cash.CloseAsync(0, 0, string.Empty, Token)).Issues[0].Code);

        // Vendas depois do fechamento ficam fora do caixa fechado.
        Advance(10);
        await SellAsync(CreateDraft((product, 1)));
        Assert.Equal(175m, (await Cash.SummarizeAsync((await Cash.FindAsync(session.Id, Token))!, Token)).Expected);

        Advance(10);
        var next = await OpenAsync(100, CashSession.LeftoverSource);
        Assert.Equal(2, next.Number);
        Assert.Equal([2L, 1L], (await Cash.GetHistoryAsync(PageRequest.All, Token)).Items.Select(item => item.Number));
    }

    [Fact]
    public async Task Abertura_sem_dinheiro_dispensa_a_origem()
    {
        Assert.Equal("cash.opening.source", (await Cash.OpenAsync(50, " ", string.Empty, Token)).Issues[0].Code);
        Assert.Equal(0m, (await OpenAsync(0, string.Empty)).OpeningAmount);
    }

    [Fact]
    public async Task Loja_que_exige_caixa_aberto_recusa_vendas_com_ele_fechado()
    {
        var product = await AddProductAsync("Boné", 50);
        await ConfigureAsync(store => store with { RequiresOpenCashRegister = true });
        var refused = await Sales.RegisterAsync(CreateDraft((product, 1)), Token);
        Assert.Equal(SaleService.ClosedRegisterCode, refused.Issues[0].Code);
        Assert.Equal(10, await GetStockAsync(product));

        await OpenAsync();
        await SellAsync(CreateDraft((product, 1)));
        Assert.Equal(9, await GetStockAsync(product));
    }

    [Fact]
    public async Task Funcionario_sem_permissao_nao_mexe_no_caixa()
    {
        await CreateAccountsAsync();
        await OpenAsync();
        await ConfigureAsync(store => store with { EmployeePermissions = [AccessRight.RegisterSales] });
        Assert.False((await Cash.AddEntryAsync(CashEntryKind.Withdrawal, 10, string.Empty, Token)).Succeeded);
        Assert.False((await Cash.CloseAsync(100, 0, string.Empty, Token)).Succeeded);
        Assert.True((await Cash.GetStateAsync(Token)).IsOpen);
    }

    [Fact]
    public async Task Dois_computadores_nao_abrem_dois_caixas()
    {
        using var companion = await OpenCompanionAsync(SingleInstance.StockManager);
        var other = companion.Get<ICashService>();
        var results = await Task.WhenAll(
            Cash.OpenAsync(100, "Cofre", string.Empty, Token),
            other.OpenAsync(80, "Cofre", string.Empty, Token));
        Assert.Single(results, result => result.Succeeded);
        Assert.Equal("cash.open.repeated", results.Single(result => !result.Succeeded).Issues[0].Code);

        // Nem gravando direto no banco.
        await using var database = await OpenDatabaseAsync();
        var duplicate = await Assert.ThrowsAsync<SqliteException>(() => database.Database.ExecuteSqlRawAsync(
            "INSERT INTO CashSessions (Number, OpenedAtUtc, OpenedBy, OpeningAmountCents, OpeningSource, OpeningNotes, ClosedBy, ClosingNotes) " +
            "VALUES (99, '2026-12-14 15:00:00', 'x', 0, '', '', '', '')",
            Token));
        Assert.Contains("UNIQUE", duplicate.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<SqliteException>(() => database.Database.ExecuteSqlRawAsync("DELETE FROM CashSessions", Token));
        Assert.Equal(1, await database.CashSessions.CountAsync(Token));
    }
}
