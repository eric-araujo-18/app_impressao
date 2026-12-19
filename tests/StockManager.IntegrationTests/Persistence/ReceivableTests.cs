using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Persistence;

/// <summary>Carnê no nome do cliente, contas a receber, recebimentos e estornos gravados no banco.</summary>
public sealed class ReceivableTests : StoreTest
{
    private static readonly DateOnly Today = new(2026, 12, 14);

    private IReceivableService Receivables => App.Get<IReceivableService>();

    private async Task<Customer> AddCustomerAsync(string name = "Maria Souza")
    {
        var result = await Customers.SaveAsync(new Customer { Name = name, Phone = "85987654321" }, Token);
        Assert.True(result.Succeeded, result.ErrorMessage);
        return result.Value!;
    }

    /// <summary>Venda de 300,00 em carnê de 3 parcelas, a primeira para 14/01/2027.</summary>
    private async Task<Sale> SellOnCarneAsync(Customer customer, decimal price = 300) =>
        await SellOnCarneAsync(customer, await AddProductAsync("Vestido de festa", price));

    private async Task<Sale> SellOnCarneAsync(Customer customer, Product product)
    {
        var price = product.Price!.Value;
        return await SellAsync(CreateDraft((product, 1)) with
        {
            CustomerId = customer.Id,
            Payments = [new SalePayment { Method = PaymentMethod.Carne, Amount = price, Installments = 3, DueDate = new DateOnly(2027, 1, 14) }],
        });
    }

    private async Task<OperationResult<ReceiptBatch>> ReceiveAsync(ReceiptDraft draft) => await Receivables.ReceiveAsync(draft, Token);

    [Fact]
    public async Task Carne_gera_parcelas_mensais_no_nome_do_cliente()
    {
        var maria = await AddCustomerAsync();
        var sale = await SellOnCarneAsync(maria);

        Assert.Equal((PaymentStatus.Pending, 300m, "Maria Souza"), (sale.PaymentStatus, sale.Outstanding, sale.CustomerName));
        Assert.Equal([100m, 100m, 100m], sale.Payments.Select(payment => payment.Amount));
        Assert.Equal(["1/3", "2/3", "3/3"], sale.Payments.Select(payment => payment.InstallmentText));
        Assert.Equal(
            [new DateOnly(2027, 1, 14), new DateOnly(2027, 2, 14), new DateOnly(2027, 3, 14)],
            sale.Payments.Select(payment => payment.DueDate!.Value));
        Assert.Equal([0, 1, 2], sale.Payments.Select(payment => payment.Position));

        var found = await Receivables.SearchAsync(new ReceivableFilter { CustomerId = maria.Id }, Token);
        Assert.Equal((3, 300m, 0m), (found.Items.Count, found.Open, found.Overdue));
        Assert.All(found.Items, item => Assert.Equal(ReceivableStatus.OnTime, item.Status));
    }

    [Fact]
    public async Task Carne_e_fiado_exigem_cliente_e_vencimento_valido()
    {
        var product = await AddProductAsync("Saia", 90);
        var maria = await AddCustomerAsync();
        async Task<string> RefusalAsync(SalePayment payment, int? customerId) =>
            (await Sales.RegisterAsync(CreateDraft((product, 1)) with { CustomerId = customerId, Payments = [payment] }, Token))
                .Issues.Select(issue => issue.Code).FirstOrDefault() ?? "gravada";

        Assert.Equal("payment.customer.required", await RefusalAsync(new SalePayment { Method = PaymentMethod.Carne, Amount = 90, Installments = 3 }, null));
        Assert.Equal("payment.customer.required", await RefusalAsync(new SalePayment { Method = PaymentMethod.StoreTab, Amount = 90 }, null));
        Assert.Equal("payment.installments.range", await RefusalAsync(new SalePayment { Method = PaymentMethod.Carne, Amount = 90, Installments = 0 }, maria.Id));
        Assert.Equal(
            "payment.due.past",
            await RefusalAsync(new SalePayment { Method = PaymentMethod.Carne, Amount = 90, Installments = 2, DueDate = Today.AddDays(-1) }, maria.Id));
        Assert.Equal(0, (await Sales.SearchAsync(new SaleFilter(), PageRequest.All, Token)).TotalCount);

        // Sem o primeiro vencimento, o carnê começa um mês depois da venda; o fiado vence no dia, se nada for dito.
        Assert.Equal("gravada", await RefusalAsync(new SalePayment { Method = PaymentMethod.Carne, Amount = 90, Installments = 2 }, maria.Id));
        Assert.Equal("gravada", await RefusalAsync(new SalePayment { Method = PaymentMethod.StoreTab, Amount = 90 }, maria.Id));
        var items = (await Receivables.SearchAsync(new ReceivableFilter(), Token)).Items;
        Assert.Equal(
            [(Today, PaymentMethod.StoreTab), (new DateOnly(2027, 1, 14), PaymentMethod.Carne), (new DateOnly(2027, 2, 14), PaymentMethod.Carne)],
            items.Select(item => (item.DueDate, item.Payment.Method)));
    }

    [Fact]
    public async Task Receber_por_saldo_quita_as_primeiras_e_vale_uma_vez_so()
    {
        var maria = await AddCustomerAsync();
        var sale = await SellOnCarneAsync(maria);
        Clock.Now = new DateTimeOffset(2027, 1, 20, 15, 0, 0, TimeSpan.Zero);

        var overdue = await Receivables.SearchAsync(new ReceivableFilter { View = ReceivableView.Overdue }, Token);
        var first = Assert.Single(overdue.Items);
        Assert.Equal((sale.Payments[0].Id, 100m), (first.Payment.Id, overdue.Overdue));

        var open = await Receivables.SearchAsync(new ReceivableFilter { CustomerId = maria.Id }, Token);
        var draft = new ReceiptDraft
        {
            Lines = LabelStudio.Domain.Services.Receivables.Allocate(open.Items, 150),
            ReceivedOn = new DateOnly(2027, 1, 20),
            Method = PaymentMethod.Pix,
            Notes = "Pagou na loja",
        };
        var received = await ReceiveAsync(draft);
        Assert.True(received.Succeeded, received.ErrorMessage);
        Assert.Equal((150m, "Maria Souza", 2), (received.Value!.Amount, received.Value.CustomerName, received.Value.Lines.Count));

        // O mesmo recebimento enviado de novo, como num clique repetido, não paga duas vezes.
        Assert.True((await ReceiveAsync(draft)).Succeeded);
        sale = (await Sales.FindAsync(sale.Id, Token))!;
        Assert.Equal((PaymentStatus.PartiallyPaid, 150m), (sale.PaymentStatus, sale.Outstanding));
        Assert.Equal([100m, 50m, 0m], sale.Payments.Select(payment => payment.ReceivedAmount));
        Assert.Equal(2, sale.Payments.Sum(payment => payment.Receipts.Count));

        var items = (await Receivables.SearchAsync(new ReceivableFilter { View = ReceivableView.All, SaleId = sale.Id }, Token)).Items;
        Assert.Equal([ReceivableStatus.Received, ReceivableStatus.Partial, ReceivableStatus.OnTime], items.Select(item => item.Status));
        Assert.Single((await Receivables.SearchAsync(new ReceivableFilter { View = ReceivableView.Received }, Token)).Items);
        Assert.Single((await Receivables.SearchAsync(new ReceivableFilter { View = ReceivableView.Partial }, Token)).Items);
        Assert.Equal(2, (await Receivables.SearchAsync(new ReceivableFilter { Text = "maria" }, Token)).Items.Count);
        Assert.Empty((await Receivables.SearchAsync(new ReceivableFilter { Method = PaymentMethod.BankSlip }, Token)).Items);
        Assert.Equal(
            [new DateOnly(2027, 2, 14)],
            (await Receivables.SearchAsync(new ReceivableFilter { Due = new DateRange(new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28)) }, Token))
                .Items.Select(item => item.DueDate));

        var batch = (await Receivables.FindBatchAsync(draft.BatchId, Token))!;
        Assert.Equal((150m, true, "Pagou na loja", PaymentMethod.Pix), (batch.Amount, batch.IsActive, batch.First.Notes, batch.First.Method));
    }

    [Fact]
    public async Task Estorno_volta_a_parcela_e_fica_registrado()
    {
        var maria = await AddCustomerAsync();
        var sale = await SellOnCarneAsync(maria);
        var draft = new ReceiptDraft { Lines = [new ReceiptLine(sale.Id, sale.Payments[0].Id, 100)], ReceivedOn = Today };
        Assert.True((await ReceiveAsync(draft)).Succeeded);

        Assert.Equal("receipt.reason", (await Receivables.ReverseAsync(draft.BatchId, "  ", Token)).Issues[0].Code);
        var reversed = await Receivables.ReverseAsync(draft.BatchId, "Lançado no carnê errado", Token);
        Assert.True(reversed.Succeeded, reversed.ErrorMessage);
        Assert.Equal("receipt.reversed", (await Receivables.ReverseAsync(draft.BatchId, "De novo", Token)).Issues[0].Code);

        sale = (await Sales.FindAsync(sale.Id, Token))!;
        Assert.Equal((PaymentStatus.Pending, 300m), (sale.PaymentStatus, sale.Outstanding));
        var receipt = Assert.Single(sale.Payments[0].Receipts);
        Assert.Equal((false, "Lançado no carnê errado"), (receipt.IsActive, receipt.ReversalReason));
        Assert.False((await Receivables.FindBatchAsync(draft.BatchId, Token))!.IsActive);
    }

    [Fact]
    public async Task Funcionario_recebe_mas_so_quem_cancela_vendas_estorna()
    {
        var maria = await AddCustomerAsync();
        var product = await AddProductAsync("Vestido de festa", 300);
        await CreateAccountsAsync();
        var sale = await SellOnCarneAsync(maria, product);
        var draft = new ReceiptDraft { Lines = [new ReceiptLine(sale.Id, sale.Payments[0].Id, 100)], ReceivedOn = Today };
        var received = await ReceiveAsync(draft);
        Assert.True(received.Succeeded, received.ErrorMessage);
        Assert.Equal("Davi", received.Value!.First.RegisteredBy);
        Assert.False((await Receivables.ReverseAsync(draft.BatchId, "Engano", Token)).Succeeded);
    }

    [Fact]
    public async Task Venda_cancelada_sai_das_contas_a_receber()
    {
        var maria = await AddCustomerAsync();
        var sale = await SellOnCarneAsync(maria);
        Assert.True((await Sales.CancelAsync(sale.Id, "Cliente desistiu", Token)).Succeeded);
        Assert.Empty((await Receivables.SearchAsync(new ReceivableFilter { View = ReceivableView.All }, Token)).Items);
        var refused = await ReceiveAsync(new ReceiptDraft { Lines = [new ReceiptLine(sale.Id, sale.Payments[0].Id, 100)], ReceivedOn = Today });
        Assert.Equal("receipt.cancelled", refused.Issues[0].Code);
    }

    [Fact]
    public async Task Recebimentos_nao_podem_ser_apagados()
    {
        var maria = await AddCustomerAsync();
        var sale = await SellOnCarneAsync(maria);
        Assert.True((await ReceiveAsync(new ReceiptDraft { Lines = [new ReceiptLine(sale.Id, sale.Payments[0].Id, 30)], ReceivedOn = Today })).Succeeded);
        await using var database = await OpenDatabaseAsync();
        await Assert.ThrowsAsync<SqliteException>(() => database.Database.ExecuteSqlRawAsync("DELETE FROM PaymentReceipts", Token));
        Assert.Equal(1, await database.PaymentReceipts.CountAsync(Token));
    }
}
