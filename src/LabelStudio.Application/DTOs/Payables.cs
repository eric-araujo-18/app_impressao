using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace LabelStudio.Application.DTOs;

/// <summary>Quais contas a tela de contas a pagar mostra.</summary>
public enum PayableView
{
    /// <summary>Tudo o que falta pagar, vencido ou não.</summary>
    Open = 0,
    OnTime = 1,
    Overdue = 2,
    Partial = 3,
    Paid = 4,
    Cancelled = 5,
    All = 6,
}

/// <summary>A que data o período do filtro se refere.</summary>
public enum PayableDate
{
    Due = 0,
    Paid = 1,
    Created = 2,
}

/// <summary>Escolha de contas a pagar.</summary>
public sealed record PayableFilter
{
    /// <summary>Descrição, número do documento ou fornecedor.</summary>
    public string? Text { get; init; }

    public int? SupplierId { get; init; }

    public PayableCategory? Category { get; init; }

    public PayableView View { get; init; } = PayableView.Open;

    public PayableDate DateKind { get; init; } = PayableDate.Due;

    public DateRange Period { get; init; } = new();
}

/// <summary>Contas encontradas e os totais delas. As canceladas aparecem, mas não somam.</summary>
/// <param name="Items">Contas, das que vencem antes às que vencem depois.</param>
/// <param name="Today">Dia de hoje na loja, para saber o que venceu.</param>
public sealed record PayableList(IReadOnlyList<Payable> Items, DateOnly Today)
{
    public static PayableList Empty { get; } = new([], default);

    public decimal Amount => Items.Where(item => !item.IsCancelled).Sum(item => item.Amount);

    public decimal Paid => Items.Where(item => !item.IsCancelled).Sum(item => item.Paid);

    public decimal Open => Items.Sum(item => item.Open);

    public decimal Overdue => Items.Where(item => item.IsOverdue(Today)).Sum(item => item.Open);
}

/// <summary>Contas vencidas e as que vencem nos próximos dias, para a tela inicial.</summary>
public sealed record PayableSummary(decimal Overdue, int OverdueCount, decimal DueSoon, int DueSoonCount)
{
    public static PayableSummary Empty { get; } = new(0, 0, 0, 0);

    /// <summary>Dias, contando hoje, em que a conta aparece como "vencendo": os mesmos do filtro "Próximos 7 dias".</summary>
    public const int DueSoonDays = 7;
}

/// <summary>Conta lançada pelo operador, que pode virar várias parcelas.</summary>
public sealed record PayableDraft
{
    public int? SupplierId { get; init; }

    public PayableCategory Category { get; init; } = PayableCategory.Merchandise;

    public string Description { get; init; } = string.Empty;

    public string Document { get; init; } = string.Empty;

    /// <summary>Valor total, quando dividido; o de cada parcela, quando repetido.</summary>
    public decimal Amount { get; init; }

    public DateOnly FirstDueOn { get; init; }

    public int Installments { get; init; } = 1;

    public InstallmentMode Mode { get; init; } = InstallmentMode.Split;

    /// <summary>Dias entre os vencimentos; nulo é o mesmo dia de cada mês.</summary>
    public int? IntervalDays { get; init; }

    public string Notes { get; init; } = string.Empty;
}

/// <summary>Pagamento de contas informado pelo operador.</summary>
public sealed record PaymentDraft
{
    /// <summary>Nasce com a janela. Gravar duas vezes o mesmo pagamento não o duplica.</summary>
    public Guid BatchId { get; init; } = Guid.NewGuid();

    public IReadOnlyList<PayableLine> Lines { get; init; } = [];

    public DateOnly PaidOn { get; init; }

    public PaymentMethod Method { get; init; } = PaymentMethod.Pix;

    /// <summary>O dinheiro saiu da gaveta: vira uma despesa no caixa aberto.</summary>
    public bool FromCashRegister { get; init; }

    public string Notes { get; init; } = string.Empty;
}
