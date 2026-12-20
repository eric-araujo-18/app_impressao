using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace StockManager.UnitTests;

/// <summary>Contas a pagar: parcelas, pagamentos no todo ou em parte, estornos e cancelamentos.</summary>
public sealed class PayablesTests
{
    private static readonly DateOnly Today = new(2026, 12, 19);

    private static readonly DateTime Now = new(2026, 12, 19, 15, 0, 0, DateTimeKind.Utc);

    private static IReadOnlyList<string> Codes(IEnumerable<ValidationIssue> issues) => [.. issues.Select(issue => issue.Code)];

    private static Payable Bill(int id, decimal amount, DateOnly due, decimal paid = 0) =>
        new() { Id = id, Amount = amount, DueOn = due, Paid = paid, Description = $"Conta {id}" };

    private static PayableSettlement Settlement(PaymentMethod method = PaymentMethod.Pix, DateOnly? paidOn = null, int? cashEntryId = null) =>
        new(Guid.NewGuid(), paidOn ?? Today, method, string.Empty, Now, Today, "ana", cashEntryId);

    [Fact]
    public void Conta_precisa_so_do_valor_e_do_vencimento()
    {
        Assert.Empty(PayableValidator.Validate(new Payable { Amount = 250, DueOn = Today }));
        Assert.Equal(["payable.amount.required"], Codes(PayableValidator.Validate(new Payable { DueOn = Today })));
        Assert.Equal(["payable.amount.cents"], Codes(PayableValidator.Validate(new Payable { Amount = 10.001m, DueOn = Today })));
        Assert.Equal(["payable.amount.limit"], Codes(PayableValidator.Validate(new Payable { Amount = Payable.MaxAmount + 1, DueOn = Today })));
        Assert.Equal(["payable.due.range"], Codes(PayableValidator.Validate(new Payable { Amount = 10, DueOn = new DateOnly(1999, 12, 1) })));
        Assert.Equal(["payable.amount.paid"], Codes(PayableValidator.Validate(new Payable { Amount = 40, Paid = 50, DueOn = Today })));
        Assert.Equal(
            ["payable.installments"],
            Codes(PayableValidator.Validate(new Payable { Amount = 10, DueOn = Today, InstallmentNumber = 3, InstallmentCount = 2 })));
        Assert.Equal(["payable.category"], Codes(PayableValidator.Validate(new Payable { Amount = 10, DueOn = Today, Category = 0 })));
    }

    [Fact]
    public void Parcelas_mensais_vencem_no_mesmo_dia_ou_no_ultimo_dia_do_mes()
    {
        Assert.Equal(
            [new DateOnly(2027, 1, 31), new DateOnly(2027, 2, 28), new DateOnly(2027, 3, 31)],
            Payables.DueDates(new DateOnly(2027, 1, 31), 3, intervalDays: null));
        Assert.Equal(
            [Today, Today.AddDays(30), Today.AddDays(60)],
            Payables.DueDates(Today, 3, intervalDays: 30));
        Assert.Single(Payables.DueDates(Today, 0, intervalDays: null));
    }

    [Fact]
    public void Dividir_poe_os_centavos_nas_primeiras_e_repetir_usa_o_mesmo_valor()
    {
        Assert.Equal([33.34m, 33.33m, 33.33m], Payables.Amounts(100, 3, InstallmentMode.Split));
        Assert.Equal([150m, 150m, 150m], Payables.Amounts(150, 3, InstallmentMode.Repeat));
        Assert.Equal([100m], Payables.Amounts(100, 0, InstallmentMode.Split));
        Assert.Equal(Payable.MaxInstallments, Payables.Amounts(600, Payable.MaxInstallments + 5, InstallmentMode.Split).Count);
    }

    [Fact]
    public void Compra_parcelada_vira_uma_conta_por_parcela_no_mesmo_grupo()
    {
        var template = new Payable
        {
            SupplierId = 4,
            Category = PayableCategory.Merchandise,
            Description = "Nota 1234",
            Document = "1234",
            Amount = 300,
            DueOn = Today,
            CreatedAtUtc = Now,
            RegisteredBy = "ana",
        };

        var plan = Payables.Plan(template, 3, InstallmentMode.Split, intervalDays: 30);

        Assert.Equal(
            [(1, 100m, Today), (2, 100m, Today.AddDays(30)), (3, 100m, Today.AddDays(60))],
            plan.Select(payable => (payable.InstallmentNumber, payable.Amount, payable.DueOn)));
        Assert.Single(plan.Select(payable => payable.GroupId).Distinct());
        Assert.All(plan, payable => Assert.Equal((4, 3, "1234", "ana"), (payable.SupplierId!.Value, payable.InstallmentCount, payable.Document, payable.RegisteredBy)));
        Assert.Equal("Nota 1234 2/3", Payables.Describe(plan[1]));
        Assert.Empty(plan.SelectMany(PayableValidator.Validate));
    }

    [Fact]
    public void Conta_sem_descricao_usa_o_nome_da_categoria()
    {
        var payable = new Payable { Category = PayableCategory.Rent, Amount = 1200, DueOn = Today };
        Assert.Equal(("Aluguel e condomínio", "Aluguel e condomínio"), (payable.Title, Payables.Describe(payable)));
    }

    [Fact]
    public void Valor_pago_quita_primeiro_as_que_vencem_antes()
    {
        var bills = new[] { Bill(1, 100, Today.AddDays(10)), Bill(2, 50, Today.AddDays(-5), paid: 20), Bill(3, 80, Today) };
        Assert.Equal(
            [new PayableLine(2, 30), new PayableLine(3, 80), new PayableLine(1, 40)],
            Payables.Allocate(bills, 150));
        Assert.Equal([new PayableLine(2, 30)], Payables.Allocate(bills, 30));
        Assert.Empty(Payables.Allocate(bills, 0));
    }

    [Fact]
    public void Pagamento_em_parte_e_depois_o_restante()
    {
        var bill = Bill(1, 300, Today.AddDays(3));
        var first = Settlement();

        Assert.Empty(Payables.Pay([bill], [new PayableLine(1, 100)], first));
        Assert.Equal((100m, 200m, PayableStatus.Partial), (bill.Paid, bill.Open, bill.GetStatus(Today)));

        // O mesmo pagamento enviado de novo não paga duas vezes.
        Assert.Empty(Payables.Pay([bill], [new PayableLine(1, 100)], first));
        Assert.Equal(100m, bill.Paid);

        Assert.Empty(Payables.Pay([bill], [new PayableLine(1, 200)], Settlement(PaymentMethod.BankSlip)));
        Assert.Equal((300m, 0m, PayableStatus.Paid, 2), (bill.Paid, bill.Open, bill.GetStatus(Today), bill.Payments.Count));
        Assert.All(bill.Payments, payment => Assert.Equal(("ana", Today), (payment.RegisteredBy, payment.PaidOn)));
    }

    [Fact]
    public void Pagamento_recusado_nao_muda_a_conta()
    {
        var bill = Bill(1, 100, Today);
        var cancelled = Bill(2, 100, Today);
        cancelled.CancelledAtUtc = Now;
        var bills = new[] { bill, cancelled };

        Assert.Equal(["payable.payment.empty"], Codes(Payables.Pay(bills, [], Settlement())));
        Assert.Equal(["payable.payment.excess"], Codes(Payables.Pay(bills, [new PayableLine(1, 100.01m)], Settlement())));
        Assert.Equal(["payable.payment.amount"], Codes(Payables.Pay(bills, [new PayableLine(1, 10.005m)], Settlement())));
        Assert.Equal(["payable.payment.future"], Codes(Payables.Pay(bills, [new PayableLine(1, 10)], Settlement(paidOn: Today.AddDays(1)))));
        Assert.Equal(["payable.payment.method"], Codes(Payables.Pay(bills, [new PayableLine(1, 10)], Settlement(PaymentMethod.Carne))));
        Assert.Equal(["payable.payment.method"], Codes(Payables.Pay(bills, [new PayableLine(1, 10)], Settlement(PaymentMethod.StoreTab))));
        Assert.Equal(["payable.payment.cash"], Codes(Payables.Pay(bills, [new PayableLine(1, 10)], Settlement(PaymentMethod.Pix, cashEntryId: 7))));
        Assert.Equal(["payable.payment.cancelled"], Codes(Payables.Pay(bills, [new PayableLine(2, 10)], Settlement())));
        Assert.Equal(["payable.payment.missing"], Codes(Payables.Pay(bills, [new PayableLine(9, 10)], Settlement())));
        Assert.Equal(
            ["payable.payment.repeated"],
            Codes(Payables.Pay(bills, [new PayableLine(1, 10), new PayableLine(1, 20)], Settlement())));
        Assert.Equal((0m, 0), (bill.Paid, bill.Payments.Count));
    }

    [Fact]
    public void Pagamento_em_dinheiro_pode_sair_da_gaveta()
    {
        var bill = Bill(1, 45, Today);
        Assert.Empty(Payables.Pay([bill], [new PayableLine(1, 45)], Settlement(PaymentMethod.Cash, cashEntryId: 12)));
        Assert.True(Assert.Single(bill.Payments).CameFromCashRegister);
        Assert.True(Payables.CanPayWith(PaymentMethod.Cash));
        Assert.False(Payables.CanPayWith(PaymentMethod.Carne));
    }

    [Fact]
    public void Estorno_pede_o_motivo_e_devolve_o_valor_a_todas_as_contas_do_pagamento()
    {
        var bills = new[] { Bill(1, 100, Today), Bill(2, 50, Today) };
        var settlement = Settlement();
        Payables.Pay(bills, [new PayableLine(1, 100), new PayableLine(2, 20)], settlement);

        Assert.Equal(["payable.reverse.reason"], Codes(Payables.Reverse(bills, settlement.BatchId, "  ", Now, "ana")));
        Assert.Empty(Payables.Reverse(bills, settlement.BatchId, "Pago na conta errada", Now, "ana"));
        Assert.Equal((0m, 0m), (bills[0].Paid, bills[1].Paid));
        Assert.All(bills.SelectMany(bill => bill.Payments), payment =>
            Assert.Equal((false, "Pago na conta errada", "ana"), (payment.IsActive, payment.ReversalReason, payment.ReversedBy)));
        Assert.Equal(["payable.reverse.missing"], Codes(Payables.Reverse(bills, settlement.BatchId, "De novo", Now, "ana")));
    }

    [Fact]
    public void Cancelar_conta_paga_exige_estornar_antes_e_o_motivo_e_opcional()
    {
        var bill = Bill(1, 100, Today);
        var settlement = Settlement();
        Payables.Pay([bill], [new PayableLine(1, 30)], settlement);

        Assert.Equal(["payable.cancel.paid"], Codes(Payables.Cancel(bill, string.Empty, Now, "ana")));
        Payables.Reverse([bill], settlement.BatchId, "Engano", Now, "ana");
        Assert.Empty(Payables.Cancel(bill, string.Empty, Now, "ana"));
        Assert.Equal((PayableStatus.Cancelled, 0m, false), (bill.GetStatus(Today), bill.Open, bill.IsOverdue(Today.AddDays(5))));
        Assert.Equal(["payable.cancel.done"], Codes(Payables.Cancel(bill, "De novo", Now, "ana")));
        Assert.Equal(["payable.change.cancelled"], Codes(Payables.Change(bill, Bill(1, 90, Today))));
    }

    [Fact]
    public void Alterar_conta_mantem_os_pagamentos()
    {
        var stored = Bill(1, 100, Today);
        Payables.Pay([stored], [new PayableLine(1, 60)], Settlement());

        var edited = new Payable { Amount = 120, DueOn = Today.AddDays(2), Category = PayableCategory.Services, Description = "  Contador ", SupplierId = 3 };
        Assert.Empty(Payables.Change(stored, edited));
        Assert.Equal(
            (120m, 60m, 60m, "Contador", PayableCategory.Services, 3, 1),
            (stored.Amount, stored.Paid, stored.Open, stored.Description, stored.Category, stored.SupplierId!.Value, stored.Payments.Count));

        Assert.Equal(["payable.amount.paid"], Codes(Payables.Change(stored, new Payable { Amount = 50, DueOn = Today })));
    }

    [Theory]
    [InlineData(1, 0, PayableStatus.OnTime)]
    [InlineData(0, 0, PayableStatus.OnTime)]
    [InlineData(-1, 0, PayableStatus.Overdue)]
    [InlineData(1, 40, PayableStatus.Partial)]
    [InlineData(-1, 40, PayableStatus.Overdue)]
    [InlineData(-1, 100, PayableStatus.Paid)]
    public void Situacao_da_conta(int days, decimal paid, PayableStatus expected)
    {
        var bill = Bill(1, 100, Today.AddDays(days), paid);
        Assert.Equal(expected, bill.GetStatus(Today));
        Assert.Equal(expected == PayableStatus.Overdue, bill.IsOverdue(Today));
    }
}
