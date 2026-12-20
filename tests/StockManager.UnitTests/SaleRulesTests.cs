using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;

namespace StockManager.UnitTests;

/// <summary>Pagamentos, situação, devoluções e cancelamento de vendas já montadas.</summary>
public sealed class SaleRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 14, 15, 0, 0, DateTimeKind.Utc);

    /// <summary>Duas camisas por 90,00 no total e um cinto por 10,00, pagos em dinheiro.</summary>
    private static Sale CreateSale(decimal received = 100) => WithStatus(new Sale
    {
        Id = 1,
        Number = 12,
        Subtotal = 110,
        ItemDiscount = 10,
        Total = 100,
        Items =
        [
            new SaleItem { Id = 1, ProductId = 5, ProductName = "Camisa", Quantity = 2, ListPrice = 50, UnitPrice = 50, Discount = 10, Total = 90 },
            new SaleItem { Id = 2, ProductId = 6, ProductName = "Cinto", Quantity = 1, ListPrice = 10, UnitPrice = 10, Total = 10 },
        ],
        Payments = [new SalePayment { Id = 1, Method = PaymentMethod.Cash, Amount = 100, ReceivedAmount = received }],
    });

    private static Sale WithStatus(Sale sale)
    {
        sale.UpdatePaymentStatus();
        return sale;
    }

    private static IReadOnlyList<string> Check(Sale sale) => [.. SaleValidator.Validate(sale).Select(issue => issue.Code)];

    [Theory]
    [InlineData(100, PaymentStatus.Paid, 0)]
    [InlineData(40, PaymentStatus.PartiallyPaid, 60)]
    [InlineData(0, PaymentStatus.Pending, 100)]
    public void Situacao_do_pagamento_vem_do_que_foi_recebido(decimal received, PaymentStatus expected, decimal outstanding)
    {
        var sale = CreateSale(received);
        Assert.Equal((expected, outstanding, received), (sale.PaymentStatus, sale.Outstanding, sale.NetReceived));
    }

    [Fact]
    public void Formas_de_pagamento_precisam_somar_o_total()
    {
        var sale = CreateSale();
        Assert.Empty(Check(sale));
        sale.Payments.Add(new SalePayment { Method = PaymentMethod.Pix, Amount = 0.01m });
        Assert.Equal(["payment.total.mismatch"], Check(sale));
        sale.Payments = [new SalePayment { Method = PaymentMethod.Pix, Amount = 60 }, new SalePayment { Method = PaymentMethod.CreditCard, Amount = 39.99m, Installments = 3 }];
        Assert.Equal(["payment.total.mismatch"], Check(sale));
        sale.Payments[1].Amount = 40;
        Assert.Empty(Check(sale));
        sale.Payments.Clear();
        Assert.Equal(["payment.total.mismatch"], Check(sale));
    }

    [Fact]
    public void Pagamento_invalido_e_explicado()
    {
        var sale = CreateSale();
        sale.Payments = [new SalePayment { Method = PaymentMethod.CreditCard, Amount = 100, ReceivedAmount = 101, Installments = 49 }];
        Assert.Equal(["payment.received.range", "payment.installments.range"], Check(sale));
        sale.Payments = [new SalePayment { Method = PaymentMethod.Pix }];
        Assert.Equal(["payment.amount.required"], Check(sale));
        Assert.Equal(["sale.items.required"], Check(new Sale()));
    }

    [Theory]
    [InlineData("Cartão 4111 1111 1111 1111", true)]
    [InlineData("4111-1111-1111-1111 val 12/30", true)]
    [InlineData("5500.0000.0000.0004", true)]
    [InlineData("4111 1111 1111 1112", false)]
    [InlineData("Ligar para 11 91234-5678", false)]
    [InlineData("NSU 123456, autorização 998877", false)]
    public void Numero_completo_de_cartao_nunca_e_aceito(string text, bool isCard)
    {
        Assert.Equal(isCard, SaleValidator.ContainsCardNumber(text));
        var sale = CreateSale();
        sale.Notes = text;
        Assert.Equal(isCard ? ["payment.card.forbidden"] : [], Check(sale));
        sale.Notes = string.Empty;
        sale.Payments[0].Notes = text;
        Assert.Equal(isCard ? ["payment.card.forbidden"] : [], Check(sale));
    }

    [Fact]
    public void Identificador_do_boleto_nao_e_confundido_com_cartao()
    {
        var sale = CreateSale();
        sale.Payments[0].Reference = "4111111111111111";
        sale.Payments[0].Method = PaymentMethod.BankSlip;
        Assert.Empty(Check(sale));
        sale.Payments[0].Method = PaymentMethod.CreditCard;
        Assert.Equal(["payment.card.forbidden"], Check(sale));
    }

    [Fact]
    public void Baixa_tem_uma_saida_por_item()
    {
        var exits = SaleOperations.CreateExits(CreateSale());
        Assert.Equal([(5, -2m), (6, -1m)], exits.Select(movement => (movement.ProductId, movement.Quantity)));
        Assert.All(exits, movement => Assert.Equal((StockMovementKind.Sale, MovementOrigin.Sale, 1, "Venda 000012"), (movement.Kind, movement.Origin, movement.SaleId, movement.Reason)));
    }

    [Fact]
    public void Devolucao_parcial_devolve_o_valor_realmente_pago()
    {
        var sale = CreateSale();
        var change = SaleOperations.Return(sale, [new ReturnLine(1, 1)], "Não serviu", Now, "ana");
        Assert.Empty(change.Issues);
        Assert.Equal((SaleStatus.PartiallyReturned, 45m, 55m, 45m), (sale.Status, sale.ReturnedTotal, sale.NetTotal, sale.RefundedTotal));
        Assert.Equal((PaymentStatus.Paid, 55m), (sale.PaymentStatus, sale.NetReceived));
        var movement = Assert.Single(change.Movements);
        Assert.Equal((5, 1m, StockMovementKind.CustomerReturn, "Não serviu"), (movement.ProductId, movement.Quantity, movement.Kind, movement.Reason));
    }

    [Fact]
    public void Devolver_tudo_em_partes_fecha_exatamente_o_valor()
    {
        var sale = CreateSale();
        sale.Items[0].Quantity = 3;
        sale.Items[0].Total = 100;
        sale.Total = 110;
        sale.Payments[0].Amount = sale.Payments[0].ReceivedAmount = 110;
        for (var count = 0; count < 3; count++)
        {
            Assert.Empty(SaleOperations.Return(sale, [new ReturnLine(1, 1)], "Troca", Now, "ana").Issues);
        }

        Assert.Equal([33.33m, 33.33m, 33.34m], sale.Returns.Select(item => item.Amount));
        Assert.Empty(SaleOperations.Return(sale, [new ReturnLine(2, 1)], "Troca", Now, "ana").Issues);
        Assert.Equal((SaleStatus.FullyReturned, 0m, 0m), (sale.Status, sale.NetTotal, sale.NetReceived));
        Assert.Equal(PaymentStatus.Cancelled, sale.PaymentStatus);
    }

    [Fact]
    public void Devolucao_de_venda_nao_paga_abate_a_divida_sem_devolver_dinheiro()
    {
        var sale = CreateSale(received: 20);
        Assert.Empty(SaleOperations.Return(sale, [new ReturnLine(1, 1)], "Troca", Now, "ana").Issues);
        Assert.Equal((0m, 20m, 35m, PaymentStatus.PartiallyPaid), (sale.RefundedTotal, sale.NetReceived, sale.Outstanding, sale.PaymentStatus));
    }

    [Fact]
    public void Peca_avariada_entra_pela_devolucao_e_sai_como_avaria()
    {
        var change = SaleOperations.Return(CreateSale(), [new ReturnLine(1, 2, IsDamaged: true)], "Rasgada", Now, "ana");
        Assert.Equal([(StockMovementKind.CustomerReturn, 2m), (StockMovementKind.Damage, -2m)], change.Movements.Select(movement => (movement.Kind, movement.Quantity)));
    }

    [Fact]
    public void Devolucao_impossivel_e_recusada_sem_mudar_a_venda()
    {
        var sale = CreateSale();
        Assert.Equal("sale.return.quantity", SaleOperations.Return(sale, [new ReturnLine(1, 3)], "x", Now, "ana").Issues[0].Code);
        Assert.Equal("sale.return.fraction", SaleOperations.Return(sale, [new ReturnLine(1, 0.5m)], "x", Now, "ana").Issues[0].Code);
        Assert.Equal("sale.return.missing", SaleOperations.Return(sale, [new ReturnLine(9, 1)], "x", Now, "ana").Issues[0].Code);
        Assert.Equal("sale.return.empty", SaleOperations.Return(sale, [new ReturnLine(1, 0)], "x", Now, "ana").Issues[0].Code);
        Assert.Equal((SaleStatus.Completed, 0m), (sale.Status, sale.ReturnedTotal));
    }

    [Fact]
    public void Devolucao_sem_motivo_e_aceita()
    {
        var sale = CreateSale();
        var change = SaleOperations.Return(sale, [new ReturnLine(1, 1)], " ", Now, "ana");
        Assert.Empty(change.Issues);
        Assert.Equal(string.Empty, Assert.Single(sale.Returns).Reason);
    }

    [Fact]
    public void Cancelar_exige_justificativa_e_devolve_o_que_falta_ao_estoque()
    {
        var sale = CreateSale();
        SaleOperations.Return(sale, [new ReturnLine(1, 1)], "Troca", Now, "ana");
        Assert.Equal("sale.cancel.reason", SaleOperations.Cancel(sale, "  ", Now, "ana").Issues[0].Code);

        var change = SaleOperations.Cancel(sale, "Cliente desistiu", Now, "ana");
        Assert.Equal([(5, 1m), (6, 1m)], change.Movements.Select(movement => (movement.ProductId, movement.Quantity)));
        Assert.Equal((SaleStatus.Cancelled, PaymentStatus.Cancelled, 0m, 0m), (sale.Status, sale.PaymentStatus, sale.NetTotal, sale.NetReceived));
        Assert.Equal(("ana", "Cliente desistiu", Now), (sale.CancelledBy, sale.CancellationReason, sale.CancelledAtUtc));
        Assert.Equal("sale.cancel.repeated", SaleOperations.Cancel(sale, "De novo", Now, "ana").Issues[0].Code);
        Assert.Equal("sale.return.cancelled", SaleOperations.Return(sale, [new ReturnLine(1, 1)], "x", Now, "ana").Issues[0].Code);
        Assert.Equal("receipt.cancelled", Receive(sale, 1, 10).Issues[0].Code);
        Assert.Empty(Receivables.Build(sale, new DateOnly(2026, 12, 14), TimeZoneInfo.Utc));
    }

    [Fact]
    public void Recebimento_posterior_atualiza_a_situacao()
    {
        var sale = CreateSale(received: 0);
        Assert.Empty(Receive(sale, 1, 30).Issues);
        Assert.Equal((PaymentStatus.PartiallyPaid, 70m), (sale.PaymentStatus, sale.Outstanding));
        Assert.Equal("receipt.range", Receive(sale, 1, 70.01m).Issues[0].Code);
        Assert.Equal("receipt.missing", Receive(sale, 9, 1).Issues[0].Code);
        Assert.Empty(Receive(sale, 1, 70).Issues);
        Assert.Equal((PaymentStatus.Paid, 0m), (sale.PaymentStatus, sale.Outstanding));
        Assert.Equal([30m, 70m], sale.Payments[0].Receipts.Select(receipt => receipt.Amount));
        Assert.Equal("receipt.range", Receive(sale, 1, 1).Issues[0].Code);
    }

    [Fact]
    public void Recebimento_nao_passa_do_que_a_venda_vale_depois_da_devolucao()
    {
        var sale = CreateSale(received: 0);
        SaleOperations.Return(sale, [new ReturnLine(1, 2)], "Troca", Now, "ana");
        Assert.Equal("receipt.range", Receive(sale, 1, 11).Issues[0].Code);
        Assert.Empty(Receive(sale, 1, 10).Issues);
        Assert.Equal(PaymentStatus.Paid, sale.PaymentStatus);
    }

    private static SaleChange Receive(Sale sale, int paymentId, decimal amount) => Receivables.Receive(
        [sale],
        [new ReceiptLine(sale.Id, paymentId, amount)],
        new ReceiptDetails(Guid.NewGuid(), new DateOnly(2026, 12, 14), PaymentMethod.Cash, string.Empty, Now, new DateOnly(2026, 12, 14), "ana"),
        TimeZoneInfo.Utc);

    [Fact]
    public void Parcela_e_informativa()
    {
        Assert.Equal(33.33m, new SalePayment { Amount = 100, Installments = 3 }.InstallmentAmount);
        Assert.Null(new SalePayment { Amount = 100, Installments = 1 }.InstallmentAmount);
    }
}
