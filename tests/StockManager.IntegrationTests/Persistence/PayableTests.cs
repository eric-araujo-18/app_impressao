using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Persistence;

/// <summary>Contas a pagar: parcelas, pagamentos no todo ou em parte, dinheiro da gaveta, estornos, cancelamentos e planilhas.</summary>
public sealed class PayableTests : StoreTest
{
    private IPayableService Bills => App.Get<IPayableService>();

    private ICashService Cash => App.Get<ICashService>();

    private DateOnly Today => DateOnly.FromDateTime(Clock.GetLocalNow().DateTime);

    private async Task<IReadOnlyList<Payable>> AddAsync(PayableDraft draft)
    {
        var result = await Bills.AddAsync(draft, Token);
        Assert.True(result.Succeeded, result.ErrorMessage);
        return result.Value!;
    }

    private async Task<IReadOnlyList<Payable>> SearchAsync(PayableFilter filter) => (await Bills.SearchAsync(filter, Token)).Items;

    private async Task<PayableList> AllAsync() => await Bills.SearchAsync(new PayableFilter { View = PayableView.All }, Token);

    private async Task<List<CsvRow>> ExportAsync(ExportRequest request)
    {
        var result = await App.Get<IExportService>().ExportAsync(request, Token);
        Assert.True(result.Succeeded, result.ErrorMessage);
        return result.Value!.Rows == 0 ? [] : [.. CsvReader.Read(result.Value.Content).Value!.Rows];
    }

    [Fact]
    public async Task Compra_parcelada_e_paga_em_partes_estornada_e_cancelada()
    {
        var supplier = (await App.Get<ISupplierService>().SaveAsync(new Supplier { Name = "Calçados Sul" }, Token)).Value!;
        var bills = await AddAsync(new PayableDraft
        {
            SupplierId = supplier.Id, Description = "Nota 1234", Document = "1234", Amount = 1000, FirstDueOn = Today.AddDays(30), Installments = 3, IntervalDays = 30,
        });
        Assert.Equal([333.34m, 333.33m, 333.33m], bills.Select(bill => bill.Amount));
        Assert.Equal([Today.AddDays(30), Today.AddDays(60), Today.AddDays(90)], bills.Select(bill => bill.DueOn));
        Assert.All(bills, bill => Assert.Equal(("Calçados Sul", "1234", 3), (bill.SupplierName, bill.Document, bill.InstallmentCount)));

        // 400 reais quitam a primeira parcela e pagam parte da segunda; mandar o mesmo pagamento de novo não paga duas vezes.
        var payment = new PaymentDraft { Lines = Payables.Allocate(bills, 400), PaidOn = Today, Method = PaymentMethod.Pix };
        Assert.True((await Bills.PayAsync(payment, Token)).Succeeded);
        Assert.True((await Bills.PayAsync(payment, Token)).Succeeded);
        var list = await AllAsync();
        Assert.Equal([333.34m, 66.66m, 0m], list.Items.Select(bill => bill.Paid));
        Assert.Equal((1000m, 400m, 600m), (list.Amount, list.Paid, list.Open));
        Assert.Equal([PayableStatus.Paid, PayableStatus.Partial, PayableStatus.OnTime], list.Items.Select(bill => bill.GetStatus(Today)));

        // As visões e os filtros da tela.
        Assert.Equal(2, (await SearchAsync(new PayableFilter())).Count);
        Assert.Single(await SearchAsync(new PayableFilter { View = PayableView.Paid }));
        Assert.Single(await SearchAsync(new PayableFilter { View = PayableView.Partial }));
        Assert.Equal(2, (await SearchAsync(new PayableFilter { View = PayableView.All, DateKind = PayableDate.Paid, Period = DateRange.Day(Today) })).Count);
        Assert.Single(await SearchAsync(new PayableFilter { View = PayableView.All, Period = DateRange.Day(Today.AddDays(60)) }));
        Assert.Equal(3, (await SearchAsync(new PayableFilter { View = PayableView.All, Text = "calcados 1234" })).Count);
        Assert.Equal(3, (await SearchAsync(new PayableFilter { View = PayableView.All, SupplierId = supplier.Id })).Count);
        Assert.Empty(await SearchAsync(new PayableFilter { View = PayableView.All, Category = PayableCategory.Rent }));

        // O estorno pede o motivo e devolve o valor às duas parcelas.
        Assert.Equal("payable.reverse.reason", (await Bills.ReverseAsync(payment.BatchId, " ", Token)).Issues[0].Code);
        Assert.True((await Bills.ReverseAsync(payment.BatchId, "Pix devolvido pelo banco", Token)).Succeeded);
        Assert.Equal(0m, (await AllAsync()).Paid);

        // Conta com pagamento só é cancelada depois do estorno; o motivo é opcional.
        Assert.True((await Bills.PayAsync(new PaymentDraft { Lines = [new PayableLine(bills[2].Id, 10)], PaidOn = Today }, Token)).Succeeded);
        Assert.Equal("payable.cancel.paid", (await Bills.CancelAsync(bills[2].Id, string.Empty, Token)).Issues[0].Code);
        Assert.True((await Bills.CancelAsync(bills[1].Id, string.Empty, Token)).Succeeded);
        list = await AllAsync();
        Assert.Equal((666.67m, 10m, 656.67m), (list.Amount, list.Paid, list.Open));
        Assert.Single(await SearchAsync(new PayableFilter { View = PayableView.Cancelled }));

        // Alterar o valor ou o vencimento mantém os pagamentos.
        var edited = list.Items[2].Clone();
        (edited.Amount, edited.DueOn) = (350, Today.AddDays(95));
        var changed = await Bills.UpdateAsync(edited, Token);
        Assert.True(changed.Succeeded, changed.ErrorMessage);
        Assert.Equal((350m, 10m, Today.AddDays(95)), (changed.Value!.Amount, changed.Value.Paid, changed.Value.DueOn));
        edited.Amount = 5;
        Assert.Equal("payable.amount.paid", (await Bills.UpdateAsync(edited, Token)).Issues[0].Code);
    }

    [Fact]
    public async Task Conta_paga_em_dinheiro_sai_da_gaveta_so_com_o_caixa_aberto()
    {
        var bill = (await AddAsync(new PayableDraft { Category = PayableCategory.Energy, Amount = 180.5m, FirstDueOn = Today }))[0];
        Assert.Equal("Energia elétrica", bill.Title);
        var payment = new PaymentDraft { Lines = [new PayableLine(bill.Id, 180.5m)], PaidOn = Today, Method = PaymentMethod.Cash, FromCashRegister = true };
        Assert.Equal(PayableService.ClosedCode, (await Bills.PayAsync(payment, Token)).Issues[0].Code);
        Assert.Equal(0m, (await AllAsync()).Paid);

        Assert.True((await Cash.OpenAsync(300, string.Empty, string.Empty, Token)).Succeeded);
        Assert.True((await Bills.PayAsync(payment, Token)).Succeeded);
        Assert.True((await Bills.PayAsync(payment, Token)).Succeeded);
        var state = await Cash.GetStateAsync(Token);
        var expense = Assert.Single(state.Open!.Entries);
        Assert.Equal((CashEntryKind.Expense, 180.5m, "Conta paga: Energia elétrica"), (expense.Kind, expense.Amount, expense.Description));
        Assert.Equal(119.5m, state.Summary!.Expected);
        var paid = Assert.Single((await AllAsync()).Items);
        Assert.Equal((expense.Id, PayableStatus.Paid), (Assert.Single(paid.Payments).CashEntryId!.Value, paid.GetStatus(Today)));

        // A planilha dos pagamentos mostra que o dinheiro saiu da gaveta.
        var rows = await ExportAsync(new ExportRequest(ExportKind.PayablePayments) { Period = DateRange.Day(Today) });
        var row = Assert.Single(rows);
        Assert.Equal(["Energia elétrica", "Dinheiro", "180,50", "Sim", "Valendo"], new[] { row[3], row[8], row[9], row[10], row[11] });
    }

    [Fact]
    public async Task Tela_inicial_mostra_as_vencidas_e_as_dos_proximos_dias()
    {
        await AddAsync(new PayableDraft { Category = PayableCategory.Rent, Amount = 1500, FirstDueOn = Today.AddDays(-2) });
        // Os 7 dias contam hoje: a água vence no sétimo dia e entra; o telefone vence no oitavo e fica de fora.
        await AddAsync(new PayableDraft { Category = PayableCategory.Water, Amount = 90, FirstDueOn = Today.AddDays(PayableSummary.DueSoonDays - 1) });
        await AddAsync(new PayableDraft { Category = PayableCategory.Phone, Amount = 120, FirstDueOn = Today.AddDays(PayableSummary.DueSoonDays) });
        Assert.Equal(new PayableSummary(1500, 1, 90, 1), await Bills.SummarizeAsync(Token));
        Assert.Equal(PayableStatus.Overdue, Assert.Single(await SearchAsync(new PayableFilter { View = PayableView.Overdue })).GetStatus(Today));
        Assert.Equal(2, (await SearchAsync(new PayableFilter { View = PayableView.OnTime })).Count);

        // A planilha mostra os dias de atraso de quem venceu.
        var rows = await ExportAsync(new ExportRequest(ExportKind.Payables));
        Assert.Equal(
            ["Aluguel e condomínio;1500,00;Vencida;2", "Água;90,00;A vencer;", "Telefone e internet;120,00;A vencer;"],
            rows.Select(row => string.Join(';', row[2], row[6], row[9], row[10])));
    }

    [Fact]
    public async Task Despesa_repetida_todo_mes_vira_uma_conta_por_mes()
    {
        var rent = await AddAsync(new PayableDraft
        {
            Category = PayableCategory.Rent, Amount = 1500, FirstDueOn = new DateOnly(2027, 1, 31), Installments = 3, Mode = InstallmentMode.Repeat,
        });
        Assert.Equal(
            [(new DateOnly(2027, 1, 31), 1500m), (new DateOnly(2027, 2, 28), 1500m), (new DateOnly(2027, 3, 31), 1500m)],
            rent.Select(bill => (bill.DueOn, bill.Amount)));
        Assert.Equal("payable.amount.required", (await Bills.AddAsync(new PayableDraft { FirstDueOn = Today }, Token)).Issues[0].Code);
        Assert.Equal("payable.installments", (await Bills.AddAsync(new PayableDraft { Amount = 10, FirstDueOn = Today, Installments = 61 }, Token)).Issues[0].Code);
        Assert.Equal("payable.amount.split", (await Bills.AddAsync(new PayableDraft { Amount = 0.05m, FirstDueOn = Today, Installments = 6 }, Token)).Issues[0].Code);
    }

    [Fact]
    public async Task Funcionario_nao_ve_nem_mexe_nas_contas_a_pagar()
    {
        var supplier = (await App.Get<ISupplierService>().SaveAsync(new Supplier { Name = "Calçados Sul" }, Token)).Value!;
        await AddAsync(new PayableDraft { SupplierId = supplier.Id, Amount = 300, FirstDueOn = Today });
        await CreateAccountsAsync();

        Assert.Equal(AccessControl.DeniedCode, (await Bills.AddAsync(new PayableDraft { Amount = 10, FirstDueOn = Today }, Token)).Issues[0].Code);
        Assert.Equal(AccessControl.DeniedCode, (await App.Get<ISupplierService>().SaveAsync(new Supplier { Name = "Outra" }, Token)).Issues[0].Code);
        Assert.Empty((await App.Get<ISupplierService>().GetFileAsync(supplier.Id, new DateRange(), Token))!.Payables);

        // Nem com a exportação liberada as contas saem em planilha.
        await ConfigureAsync(store => store with { EmployeePermissions = [.. store.EmployeePermissions, AccessRight.ExchangeData] });
        Assert.Equal(AccessControl.DeniedCode, (await App.Get<IExportService>().ExportAsync(new ExportRequest(ExportKind.Payables), Token)).Issues[0].Code);
        Assert.True((await App.Get<IExportService>().ExportAsync(new ExportRequest(ExportKind.Suppliers), Token)).Succeeded);
    }

    [Fact]
    public async Task Contas_e_pagamentos_nao_podem_ser_apagados_nem_direto_no_banco()
    {
        var bill = (await AddAsync(new PayableDraft { Amount = 50, FirstDueOn = Today }))[0];
        Assert.True((await Bills.PayAsync(new PaymentDraft { Lines = [new PayableLine(bill.Id, 50)], PaidOn = Today }, Token)).Succeeded);

        await using var database = await OpenDatabaseAsync();
        await Assert.ThrowsAsync<SqliteException>(() => database.Database.ExecuteSqlRawAsync("DELETE FROM PayablePayments", Token));
        await Assert.ThrowsAsync<SqliteException>(() => database.Database.ExecuteSqlRawAsync("DELETE FROM Payables", Token));
        Assert.Equal((1, 1), (await database.Payables.CountAsync(Token), await database.PayablePayments.CountAsync(Token)));
    }
}
