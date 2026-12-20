using LabelStudio.Domain.Enums;

namespace LabelStudio.Domain.Entities;

/// <summary>
/// Conta a pagar: uma parcela de uma compra de fornecedor ou uma despesa da loja, como o aluguel. Nunca é apagada: a lançada por engano é
/// cancelada, com o motivo, e o pagamento errado é estornado.
/// </summary>
public sealed class Payable
{
    public const int DescriptionMaxLength = 120;
    public const int DocumentMaxLength = 60;
    public const int NotesMaxLength = 500;
    public const int ReasonMaxLength = 200;
    public const int MaxInstallments = 60;
    public const decimal MaxAmount = 9_999_999.99m;

    public int Id { get; set; }

    /// <summary>Parcelas lançadas juntas têm o mesmo grupo.</summary>
    public Guid GroupId { get; set; } = Guid.NewGuid();

    public int? SupplierId { get; set; }

    public Supplier? Supplier { get; set; }

    public PayableCategory Category { get; set; } = PayableCategory.Merchandise;

    /// <summary>Do que é a conta; opcional, porque a categoria e o fornecedor muitas vezes já dizem tudo.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>Número da nota fiscal, do boleto ou de outro documento.</summary>
    public string Document { get; set; } = string.Empty;

    public int InstallmentNumber { get; set; } = 1;

    public int InstallmentCount { get; set; } = 1;

    public DateOnly DueOn { get; set; }

    public decimal Amount { get; set; }

    /// <summary>Soma dos pagamentos que não foram estornados.</summary>
    public decimal Paid { get; set; }

    public string Notes { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }

    public string RegisteredBy { get; set; } = string.Empty;

    public DateTime? CancelledAtUtc { get; set; }

    public string CancelledBy { get; set; } = string.Empty;

    public string CancellationReason { get; set; } = string.Empty;

    public List<PayablePayment> Payments { get; set; } = [];

    public bool IsCancelled => CancelledAtUtc is not null;

    /// <summary>O que falta pagar; zero nas canceladas.</summary>
    public decimal Open => IsCancelled ? 0 : Math.Max(0, Amount - Paid);

    public bool IsOpen => Open > 0;

    public bool IsInstallment => InstallmentCount > 1;

    public string InstallmentText => $"{InstallmentNumber}/{InstallmentCount}";

    /// <summary>A descrição, ou a categoria quando não há descrição.</summary>
    public string Title => Description.Length > 0 ? Description : Category.ToDisplayName();

    /// <summary>Quem recebe: o fornecedor, quando há um.</summary>
    public string SupplierName => Supplier?.Name ?? string.Empty;

    /// <summary>Situação da conta no dia. Uma conta vencida aparece como vencida mesmo paga em parte, como nas contas a receber.</summary>
    public PayableStatus GetStatus(DateOnly today) => this switch
    {
        { IsCancelled: true } => PayableStatus.Cancelled,
        { IsOpen: false } => PayableStatus.Paid,
        _ when DueOn < today => PayableStatus.Overdue,
        { Paid: > 0 } => PayableStatus.Partial,
        _ => PayableStatus.OnTime,
    };

    public bool IsOverdue(DateOnly today) => IsOpen && DueOn < today;

    public Payable Clone()
    {
        var copy = (Payable)MemberwiseClone();
        copy.Payments = [.. Payments];
        return copy;
    }

    public override string ToString() => IsInstallment ? $"{Title} {InstallmentText}" : Title;
}

/// <summary>Pagamento, no todo ou em parte, de uma conta. O estornado continua registrado, com o motivo.</summary>
public sealed class PayablePayment
{
    public const int NotesMaxLength = 200;

    public int Id { get; set; }

    /// <summary>Pagamentos feitos juntos, de uma ou mais contas, têm o mesmo lote.</summary>
    public Guid BatchId { get; set; }

    public int PayableId { get; set; }

    /// <summary>Dia em que a conta foi paga, como o operador informou; pode ser anterior ao registro.</summary>
    public DateOnly PaidOn { get; set; }

    public DateTime RegisteredAtUtc { get; set; }

    public decimal Amount { get; set; }

    public PaymentMethod Method { get; set; } = PaymentMethod.Pix;

    /// <summary>Despesa lançada no caixa, quando o dinheiro saiu da gaveta.</summary>
    public int? CashEntryId { get; set; }

    public string Notes { get; set; } = string.Empty;

    public string RegisteredBy { get; set; } = string.Empty;

    public DateTime? ReversedAtUtc { get; set; }

    public string ReversedBy { get; set; } = string.Empty;

    public string ReversalReason { get; set; } = string.Empty;

    public bool IsActive => ReversedAtUtc is null;

    public bool CameFromCashRegister => CashEntryId is not null;
}
