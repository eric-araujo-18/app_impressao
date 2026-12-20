using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace StockManager.UnitTests;

/// <summary>Conta do dinheiro da gaveta e regras de abertura, lançamentos e fechamento do caixa.</summary>
public sealed class CashRegisterTests
{
    private static IReadOnlyList<string> Codes(IEnumerable<ValidationIssue> issues) => [.. issues.Select(issue => issue.Code)];

    [Fact]
    public void Gaveta_esperada_soma_o_dinheiro_que_entrou_e_tira_o_que_saiu()
    {
        var session = new CashSession
        {
            OpeningAmount = 100,
            Entries =
            [
                new CashEntry { Kind = CashEntryKind.Addition, Amount = 50 },
                new CashEntry { Kind = CashEntryKind.Withdrawal, Amount = 80 },
                new CashEntry { Kind = CashEntryKind.Expense, Amount = 20, Description = "Café" },
            ],
        };
        var counter = new Sale
        {
            Total = 100,
            Payments =
            [
                new SalePayment { Method = PaymentMethod.Cash, Amount = 60, ReceivedAmount = 60 },
                new SalePayment { Method = PaymentMethod.Pix, Amount = 40, ReceivedAmount = 40 },
            ],
        };
        var receivedLater = new PaymentReceipt { Method = PaymentMethod.Cash, Amount = 100 };
        var carne = new Sale
        {
            Total = 300,
            Payments =
            [
                new SalePayment { Method = PaymentMethod.Carne, Amount = 100, ReceivedAmount = 100, InstallmentNumber = 1, Installments = 3, Receipts = [receivedLater] },
                new SalePayment { Method = PaymentMethod.Carne, Amount = 100, InstallmentNumber = 2, Installments = 3 },
                new SalePayment { Method = PaymentMethod.Carne, Amount = 100, InstallmentNumber = 3, Installments = 3 },
            ],
        };
        var receipts = new List<PaymentReceipt>
        {
            receivedLater,
            new() { Method = PaymentMethod.Pix, Amount = 30 },
            new() { Method = PaymentMethod.Cash, Amount = 10, ReversedAtUtc = DateTime.UtcNow },
        };

        var summary = CashRegister.Summarize(session, new CashActivity([counter, carne], receipts, Refunds: 15));

        Assert.Equal((100m, 60m, 100m, 50m, 80m, 20m), (summary.Opening, summary.CashSales, summary.CashReceipts, summary.Additions, summary.Withdrawals, summary.Expenses));
        Assert.Equal(210m, summary.Expected);
        Assert.Equal(
            [(PaymentMethod.Cash, 60m, 100m), (PaymentMethod.Pix, 40m, 30m)],
            summary.Methods.Select(method => (method.Method, method.AtSales, method.Receipts)));
        Assert.Equal((230m, 2, 400m, 300m, 15m), (summary.Received, summary.SalesCount, summary.SalesTotal, summary.Deferred, summary.Refunds));
    }

    [Fact]
    public void Caixa_sem_movimento_espera_so_o_troco_inicial()
    {
        var summary = CashRegister.Summarize(new CashSession { OpeningAmount = 150 }, new CashActivity([], [], 0));
        Assert.Equal((150m, 0m, 0), (summary.Expected, summary.Received, summary.Methods.Count));
    }

    [Fact]
    public void Abertura_aceita_o_troco_sem_dizer_de_onde_veio()
    {
        Assert.Empty(CashRegister.ValidateOpening(new CashSession { OpeningAmount = 0 }));
        Assert.Empty(CashRegister.ValidateOpening(new CashSession { OpeningAmount = 50, OpeningSource = CashSession.LeftoverSource }));
        Assert.Empty(CashRegister.ValidateOpening(new CashSession { OpeningAmount = 50 }));
        Assert.Equal(["cash.opening.amount"], Codes(CashRegister.ValidateOpening(new CashSession { OpeningAmount = -1 })));
        Assert.Equal(["cash.opening.amount"], Codes(CashRegister.ValidateOpening(new CashSession { OpeningAmount = 0.001m, OpeningSource = "Cofre" })));
        Assert.Equal(["cash.opening.amount"], Codes(CashRegister.ValidateOpening(new CashSession { OpeningAmount = CashRegister.MaxAmount + 1, OpeningSource = "Cofre" })));
        Assert.Equal(
            ["cash.opening.source.length"],
            Codes(CashRegister.ValidateOpening(new CashSession { OpeningAmount = 10, OpeningSource = new string('a', CashSession.SourceMaxLength + 1) })));
    }

    [Fact]
    public void Lancamento_do_caixa_pede_so_o_tipo_e_o_valor()
    {
        Assert.Empty(CashRegister.ValidateEntry(new CashEntry { Kind = CashEntryKind.Withdrawal, Amount = 30 }));
        Assert.Empty(CashRegister.ValidateEntry(new CashEntry { Kind = CashEntryKind.Expense, Amount = 12.5m, Description = "Material de limpeza" }));
        Assert.Empty(CashRegister.ValidateEntry(new CashEntry { Kind = CashEntryKind.Expense, Amount = 12.5m }));
        Assert.Equal(
            ["cash.entry.description.length"],
            Codes(CashRegister.ValidateEntry(new CashEntry { Kind = CashEntryKind.Expense, Amount = 1, Description = new string('a', CashEntry.DescriptionMaxLength + 1) })));
        Assert.Equal(["cash.entry.amount"], Codes(CashRegister.ValidateEntry(new CashEntry { Kind = CashEntryKind.Addition, Amount = 0 })));
        Assert.Equal(["cash.entry.kind"], Codes(CashRegister.ValidateEntry(new CashEntry { Kind = 0, Amount = 10 })));
        Assert.Equal(
            [50m, -30m, -20m],
            new[] { CashEntryKind.Addition, CashEntryKind.Withdrawal, CashEntryKind.Expense }
                .Zip(new[] { 50m, 30m, 20m }, (kind, amount) => new CashEntry { Kind = kind, Amount = amount }.SignedAmount));
    }

    [Fact]
    public void Fechamento_deixa_na_gaveta_no_maximo_o_que_foi_contado()
    {
        Assert.Empty(CashRegister.ValidateClosing(320, 100, "Sobrou troco"));
        Assert.Empty(CashRegister.ValidateClosing(0, 0, string.Empty));
        Assert.Equal(["cash.closing.left"], Codes(CashRegister.ValidateClosing(100, 120, string.Empty)));
        Assert.Equal(["cash.closing.left"], Codes(CashRegister.ValidateClosing(100, -1, string.Empty)));
        Assert.Contains("cash.closing.counted", Codes(CashRegister.ValidateClosing(-5, 0, string.Empty)));
        Assert.Equal(
            ["cash.closing.notes.length"],
            Codes(CashRegister.ValidateClosing(10, 0, new string('a', CashSession.NotesMaxLength + 1))));
        Assert.Equal(-20m, new CashSession { ExpectedAmount = 340, CountedAmount = 320 }.Difference);
    }
}
