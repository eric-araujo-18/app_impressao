using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace StockManager.UnitTests;

/// <summary>Carnê, parcelas a receber, recebimentos e estornos.</summary>
public sealed class ReceivablesTests
{
    private static readonly DateTime Now = new(2027, 1, 15, 15, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = new(2027, 1, 15);

    /// <summary>Venda de 300,00 em carnê de 3 parcelas, feita em 10/11/2026, com vencimentos em 10/12, 10/01 e 10/02.</summary>
    private static Sale CreateCarneSale()
    {
        var installments = Receivables.SplitInstallments(
            new SalePayment { Method = PaymentMethod.Carne, Amount = 300, Installments = 3 },
            new DateOnly(2026, 12, 10));
        var position = 0;
        foreach (var installment in installments)
        {
            position++;
            installment.Id = position;
            installment.Position = position;
        }

        var sale = new Sale
        {
            Id = 7,
            Number = 20,
            SoldAtUtc = new DateTime(2026, 11, 10, 15, 0, 0, DateTimeKind.Utc),
            CustomerId = 3,
            CustomerName = "Maria Souza",
            Subtotal = 300,
            Total = 300,
            Payments = [.. installments],
        };
        sale.UpdatePaymentStatus();
        return sale;
    }

    private static ReceiptDetails Details(
        Guid? batchId = null,
        DateOnly? receivedOn = null,
        PaymentMethod method = PaymentMethod.Cash,
        string notes = "") =>
        new(batchId ?? Guid.NewGuid(), receivedOn ?? Today, method, notes, Now, Today, "ana");

    private static SaleChange Receive(Sale sale, ReceiptDetails details, params (int PaymentId, decimal Amount)[] lines) =>
        Receivables.Receive([sale], [.. lines.Select(line => new ReceiptLine(sale.Id, line.PaymentId, line.Amount))], details, TimeZoneInfo.Utc);

    [Fact]
    public void Carne_divide_o_valor_sem_perder_centavos_e_vence_todo_mes()
    {
        var parts = Receivables.SplitInstallments(
            new SalePayment { Method = PaymentMethod.Carne, Amount = 100, Installments = 3, Notes = "Cliente antiga" },
            new DateOnly(2027, 1, 31));

        Assert.Equal([33.34m, 33.33m, 33.33m], parts.Select(part => part.Amount));
        Assert.Equal(
            [new DateOnly(2027, 1, 31), new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 31)],
            parts.Select(part => part.DueDate!.Value));
        Assert.Equal(["1/3", "2/3", "3/3"], parts.Select(part => part.InstallmentText));
        Assert.All(parts, part => Assert.Equal((PaymentMethod.Carne, 3, "Cliente antiga", 0m), (part.Method, part.Installments!.Value, part.Notes, part.ReceivedAmount)));
        Assert.Equal(Receivables.DueDates(new DateOnly(2027, 1, 31), 3), parts.Select(part => part.DueDate!.Value));
    }

    [Fact]
    public void Entrada_no_carne_quita_as_primeiras_parcelas()
    {
        var parts = Receivables.SplitInstallments(
            new SalePayment { Method = PaymentMethod.Carne, Amount = 100, ReceivedAmount = 50, Installments = 3 },
            new DateOnly(2027, 1, 10));

        Assert.Equal([33.34m, 16.66m, 0m], parts.Select(part => part.ReceivedAmount));
    }

    [Fact]
    public void Situacao_de_cada_parcela_depende_do_vencimento_e_do_que_foi_pago()
    {
        var sale = CreateCarneSale();
        Assert.Empty(Receive(sale, Details(receivedOn: new DateOnly(2026, 12, 9)), (1, 100), (2, 40)).Issues);

        var items = Receivables.Build(sale, Today, TimeZoneInfo.Utc);
        Assert.Equal(
            [ReceivableStatus.Received, ReceivableStatus.Overdue, ReceivableStatus.OnTime],
            items.Select(item => item.Status));
        Assert.Equal([0m, 60m, 100m], items.Select(item => item.Open));
        Assert.True(items[1].IsPartial);

        var before = Receivables.Build(sale, new DateOnly(2027, 1, 5), TimeZoneInfo.Utc);
        Assert.Equal(ReceivableStatus.Partial, before[1].Status);
        Assert.Equal("2/3 da venda 000020", Receivables.Describe(before[1]));
        Assert.Equal(PaymentStatus.PartiallyPaid, sale.PaymentStatus);
    }

    [Fact]
    public void Devolucao_abate_as_ultimas_parcelas()
    {
        var sale = CreateCarneSale();
        sale.ReturnedTotal = 120;

        var items = Receivables.Build(sale, new DateOnly(2026, 12, 1), TimeZoneInfo.Utc);
        Assert.Equal([100m, 80m, 0m], items.Select(item => item.Open));
        Assert.Equal([100m, 80m, 0m], items.Select(item => item.Amount));
        Assert.Equal(ReceivableStatus.Waived, items[2].Status);
        Assert.Equal(sale.Outstanding, items.Sum(item => item.Open));
        Assert.Equal("receipt.range", Receive(sale, Details(), (3, 1)).Issues[0].Code);
    }

    [Fact]
    public void Receber_por_saldo_paga_primeiro_as_que_vencem_antes()
    {
        var sale = CreateCarneSale();
        var items = Receivables.Build(sale, Today, TimeZoneInfo.Utc);

        var lines = Receivables.Allocate(items.Reverse(), 150);
        Assert.Equal([(1, 100m), (2, 50m)], lines.Select(line => (line.PaymentId, line.Amount)));
        Assert.Equal(3, Receivables.Allocate(items, 1000).Count);
        Assert.Empty(Receivables.Allocate(items, 0));
    }

    [Fact]
    public void Recebimento_repetido_nao_e_registrado_de_novo()
    {
        var sale = CreateCarneSale();
        var details = Details();
        Assert.Empty(Receive(sale, details, (1, 100)).Issues);
        Assert.Empty(Receive(sale, details, (1, 100)).Issues);

        var receipt = Assert.Single(sale.Payments[0].Receipts);
        Assert.Equal((100m, PaymentMethod.Cash, "ana", Today, 0m), (receipt.Amount, receipt.Method, receipt.RegisteredBy, receipt.ReceivedOn, sale.Payments[0].ReceivedAtSale));
        Assert.Equal(100m, sale.Payments[0].ReceivedAmount);
    }

    [Fact]
    public void Recebimento_invalido_e_recusado_sem_mudar_a_venda()
    {
        var sale = CreateCarneSale();
        Assert.Equal("receipt.method", Receive(sale, Details(method: PaymentMethod.Carne), (1, 10)).Issues[0].Code);
        Assert.Equal("receipt.future", Receive(sale, Details(receivedOn: Today.AddDays(1)), (1, 10)).Issues[0].Code);
        Assert.Equal("receipt.early", Receive(sale, Details(receivedOn: new DateOnly(2026, 11, 9)), (1, 10)).Issues[0].Code);
        Assert.Equal("payment.card.forbidden", Receive(sale, Details(notes: "4111 1111 1111 1111"), (1, 10)).Issues[0].Code);
        Assert.Equal("receipt.repeated", Receive(sale, Details(), (1, 10), (1, 5)).Issues[0].Code);
        Assert.Equal("receipt.empty", Receive(sale, Details(), (1, 0)).Issues[0].Code);
        Assert.Equal("receipt.range", Receive(sale, Details(), (1, 100.01m)).Issues[0].Code);
        Assert.Equal("receipt.range", Receive(sale, Details(), (1, -5)).Issues[0].Code);
        Assert.Equal("receipt.missing", Receive(sale, Details(), (9, 5)).Issues[0].Code);

        Assert.All(sale.Payments, payment => Assert.Empty(payment.Receipts));
        Assert.Equal((PaymentStatus.Pending, 300m), (sale.PaymentStatus, sale.Outstanding));
    }

    [Fact]
    public void Estorno_desfaz_o_recebimento_inteiro_e_guarda_o_motivo()
    {
        var sale = CreateCarneSale();
        var batch = Guid.NewGuid();
        Assert.Empty(Receive(sale, Details(batch), (1, 100), (2, 20)).Issues);
        Assert.Equal(PaymentStatus.PartiallyPaid, sale.PaymentStatus);

        Assert.Equal("receipt.reason", Receivables.Reverse([sale], batch, " ", Now, "rui").Issues[0].Code);
        Assert.Equal("receipt.missing", Receivables.Reverse([sale], Guid.NewGuid(), "Engano", Now, "rui").Issues[0].Code);
        Assert.Empty(Receivables.Reverse([sale], batch, "Lançado na venda errada", Now, "rui").Issues);

        var receipts = sale.Payments.SelectMany(payment => payment.Receipts).ToList();
        Assert.Equal(2, receipts.Count);
        Assert.All(receipts, receipt => Assert.Equal((false, "rui", "Lançado na venda errada"), (receipt.IsActive, receipt.ReversedBy, receipt.ReversalReason)));
        Assert.Equal((PaymentStatus.Pending, 300m), (sale.PaymentStatus, sale.Outstanding));
        Assert.Equal("receipt.reversed", Receivables.Reverse([sale], batch, "De novo", Now, "rui").Issues[0].Code);

        // A parcela volta a poder ser recebida.
        Assert.Empty(Receive(sale, Details(), (1, 100)).Issues);
    }

    [Fact]
    public void Estorno_nao_vale_depois_de_devolver_dinheiro_ao_cliente()
    {
        var sale = CreateCarneSale();
        var batch = Guid.NewGuid();
        Assert.Empty(Receive(sale, Details(batch), (1, 100), (2, 100), (3, 100)).Issues);
        sale.ReturnedTotal = 100;
        sale.RefundedTotal = 100;

        Assert.Equal("receipt.refunded", Receivables.Reverse([sale], batch, "Engano", Now, "rui").Issues[0].Code);

        sale.Status = SaleStatus.Cancelled;
        Assert.Equal("receipt.cancelled", Receivables.Reverse([sale], batch, "Engano", Now, "rui").Issues[0].Code);
    }

    [Fact]
    public void Formas_a_prazo_pedem_cliente_e_nao_quitam_parcelas()
    {
        Assert.Equal(
            [PaymentMethod.BankSlip, PaymentMethod.Carne, PaymentMethod.Cheque, PaymentMethod.StoreTab],
            Enum.GetValues<PaymentMethod>().Where(method => method.IsDeferred()).Order());
        Assert.Equal(
            [PaymentMethod.Carne, PaymentMethod.StoreTab],
            Enum.GetValues<PaymentMethod>().Where(method => method.RequiresCustomer()).Order());
        Assert.True(PaymentMethod.Pix.CanSettleInstallments());
        Assert.False(PaymentMethod.StoreTab.CanSettleInstallments());
        Assert.Equal(("Carnê", "Fiado"), (PaymentMethod.Carne.ToDisplayName(), PaymentMethod.StoreTab.ToDisplayName()));
    }
}
