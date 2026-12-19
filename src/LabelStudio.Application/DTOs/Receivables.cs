using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace LabelStudio.Application.DTOs;

/// <summary>Quais parcelas a tela de contas a receber mostra.</summary>
public enum ReceivableView
{
    /// <summary>Tudo o que falta receber, vencido ou não.</summary>
    Open = 0,
    OnTime = 1,
    Overdue = 2,
    Partial = 3,
    Received = 4,
    All = 5,
}

/// <summary>Escolha de parcelas a receber.</summary>
public sealed record ReceivableFilter
{
    /// <summary>Número da venda ou nome do cliente.</summary>
    public string? Text { get; init; }

    public int? CustomerId { get; init; }

    public int? SaleId { get; init; }

    /// <summary>Forma combinada na venda, como carnê ou fiado.</summary>
    public PaymentMethod? Method { get; init; }

    public ReceivableView View { get; init; } = ReceivableView.Open;

    /// <summary>Período de vencimento.</summary>
    public DateRange Due { get; init; } = new();
}

/// <summary>Parcelas encontradas e os totais delas.</summary>
public sealed record ReceivableList(IReadOnlyList<Receivable> Items)
{
    public static ReceivableList Empty { get; } = new([]);

    /// <summary>Soma das parcelas, depois das devoluções.</summary>
    public decimal Amount => Items.Sum(item => item.Amount);

    public decimal Received => Items.Sum(item => item.Received);

    public decimal Open => Items.Sum(item => item.Open);

    public decimal Overdue => Items.Where(item => item.IsOverdue).Sum(item => item.Open);
}

/// <summary>Pagamento de parcelas informado pelo operador.</summary>
public sealed record ReceiptDraft
{
    /// <summary>Nasce com a janela. Gravar duas vezes o mesmo recebimento não o duplica.</summary>
    public Guid BatchId { get; init; } = Guid.NewGuid();

    public IReadOnlyList<ReceiptLine> Lines { get; init; } = [];

    public DateOnly ReceivedOn { get; init; }

    public PaymentMethod Method { get; init; } = PaymentMethod.Cash;

    public string Notes { get; init; } = string.Empty;
}

/// <summary>Um recebimento gravado, com as parcelas que ele pagou, para o comprovante.</summary>
/// <param name="BatchId">Identificador do recebimento.</param>
/// <param name="Lines">Parcelas pagas, com a venda e o que ainda falta de cada uma.</param>
public sealed record ReceiptBatch(Guid BatchId, IReadOnlyList<ReceiptBatchLine> Lines)
{
    public PaymentReceipt First => Lines[0].Receipt;

    public decimal Amount => Lines.Sum(line => line.Receipt.Amount);

    public bool IsActive => Lines.Any(line => line.Receipt.IsActive);

    /// <summary>Clientes das vendas pagas; normalmente um só.</summary>
    public string CustomerName => string.Join(", ", Lines.Select(line => line.Sale.CustomerName).Distinct());
}

/// <param name="Sale">Venda.</param>
/// <param name="Payment">Parcela.</param>
/// <param name="Receipt">Quanto foi pago dela neste recebimento.</param>
/// <param name="Open">O que ainda falta da parcela.</param>
public sealed record ReceiptBatchLine(Sale Sale, SalePayment Payment, PaymentReceipt Receipt, decimal Open);

/// <summary>Situação do caixa da loja.</summary>
/// <param name="Open">Caixa aberto; nulo quando está fechado.</param>
/// <param name="Summary">Resumo do caixa aberto até agora.</param>
/// <param name="LastClosed">Último caixa fechado, para sugerir o troco inicial do próximo.</param>
public sealed record CashState(CashSession? Open, CashSummary? Summary, CashSession? LastClosed)
{
    public bool IsOpen => Open is not null;
}
