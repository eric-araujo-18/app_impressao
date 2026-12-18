using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace LabelStudio.Domain.Entities;

/// <summary>
/// Registro de uma venda negociada e paga fora do sistema. Depois de gravada não é editada nem excluída: só pode ser devolvida, no todo ou
/// em parte, ou cancelada.
/// </summary>
public sealed class Sale
{
    public const int NotesMaxLength = 1000;
    public const int ReasonMaxLength = 300;
    public const int PersonMaxLength = 80;
    public const string UnidentifiedCustomer = "Consumidor não identificado";

    public int Id { get; set; }

    /// <summary>Nasce com a venda em preparação; gravar duas vezes o mesmo identificador não cria outra venda.</summary>
    public Guid PublicId { get; set; } = Guid.NewGuid();

    /// <summary>Número sequencial, sem repetição.</summary>
    public long Number { get; set; }

    public int? CustomerId { get; set; }

    public Customer? Customer { get; set; }

    /// <summary>Nome no momento da venda.</summary>
    public string CustomerName { get; set; } = UnidentifiedCustomer;

    public DateTime SoldAtUtc { get; set; }

    public SaleStatus Status { get; set; } = SaleStatus.Completed;

    public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Pending;

    /// <summary>Soma dos itens pelo preço de venda, antes de promoções e descontos.</summary>
    public decimal Subtotal { get; set; }

    public decimal PromotionDiscount { get; set; }

    /// <summary>Descontos dados pelo operador em itens.</summary>
    public decimal ItemDiscount { get; set; }

    /// <summary>Desconto dado pelo operador sobre o total, já rateado entre os itens.</summary>
    public decimal SaleDiscount { get; set; }

    public decimal Total { get; set; }

    /// <summary>Valor das mercadorias devolvidas, pelo preço efetivamente cobrado.</summary>
    public decimal ReturnedTotal { get; set; }

    /// <summary>Dinheiro que o operador informou ter devolvido ao cliente.</summary>
    public decimal RefundedTotal { get; set; }

    public string Notes { get; set; } = string.Empty;

    /// <summary>Quem autorizou um desconto acima do limite; vazio quando não foi preciso.</summary>
    public string DiscountAuthorizedBy { get; set; } = string.Empty;

    public string RegisteredBy { get; set; } = string.Empty;

    public DateTime? CancelledAtUtc { get; set; }

    public string CancelledBy { get; set; } = string.Empty;

    public string CancellationReason { get; set; } = string.Empty;

    public List<SaleItem> Items { get; set; } = [];

    public List<SalePayment> Payments { get; set; } = [];

    public List<SaleReturn> Returns { get; set; } = [];

    public decimal TotalDiscount => PromotionDiscount + ItemDiscount + SaleDiscount;

    /// <summary>O que a venda vale hoje: canceladas não valem nada e devoluções reduzem o valor.</summary>
    public decimal NetTotal => Status == SaleStatus.Cancelled ? 0 : Total - ReturnedTotal;

    /// <summary>Recebido, descontado o que voltou para o cliente.</summary>
    public decimal NetReceived => Payments.Sum(payment => payment.ReceivedAmount) - RefundedTotal;

    /// <summary>O que ainda falta receber. Nunca é contado como recebido.</summary>
    public decimal Outstanding => Math.Max(0, NetTotal - NetReceived);

    public string NumberText => BrazilianFormat.SaleNumber(Number);

    /// <summary>Recalcula a situação a partir do que o operador informou ter recebido.</summary>
    public void UpdatePaymentStatus() => PaymentStatus = this switch
    {
        { Status: SaleStatus.Cancelled } or { Status: SaleStatus.FullyReturned, NetReceived: 0 } => PaymentStatus.Cancelled,
        { Outstanding: 0 } => PaymentStatus.Paid,
        { NetReceived: > 0 } => PaymentStatus.PartiallyPaid,
        _ => PaymentStatus.Pending,
    };

    public override string ToString() => $"Venda {NumberText}";
}

/// <summary>Item de venda. Nome, preço e custo são os do momento da venda: mudanças no cadastro não os alteram.</summary>
public sealed class SaleItem
{
    public int Id { get; set; }

    public int SaleId { get; set; }

    public int Position { get; set; }

    public int ProductId { get; set; }

    public Product? Product { get; set; }

    public string ProductName { get; set; } = string.Empty;

    public string ProductCode { get; set; } = string.Empty;

    public string Size { get; set; } = string.Empty;

    public string Color { get; set; } = string.Empty;

    public MeasureUnit Unit { get; set; } = MeasureUnit.Unit;

    public decimal Quantity { get; set; }

    /// <summary>Preço de venda do cadastro.</summary>
    public decimal ListPrice { get; set; }

    /// <summary>Preço aplicado antes dos descontos do operador: o promocional, quando valia.</summary>
    public decimal UnitPrice { get; set; }

    /// <summary>Custo do cadastro, para estimar a margem; nulo quando não informado.</summary>
    public decimal? UnitCost { get; set; }

    /// <summary>Vendido pelo preço de atacado.</summary>
    public bool IsWholesale { get; set; }

    public decimal Discount { get; set; }

    /// <summary>Parte deste item no desconto sobre o total.</summary>
    public decimal SaleDiscountShare { get; set; }

    public decimal Total { get; set; }

    public decimal ReturnedQuantity { get; set; }

    /// <summary>Valor já devolvido deste item; a última devolução leva os centavos que sobrarem.</summary>
    public decimal ReturnedAmount { get; set; }

    public decimal ReturnableQuantity => Quantity - ReturnedQuantity;

    public string Description => string.Join(" · ", new[] { ProductName, Size, Color }.Where(part => part.Length > 0));

    /// <summary>Valor de uma devolução parcial pelo preço efetivamente pago.</summary>
    public decimal GetReturnAmount(decimal quantity) =>
        quantity >= ReturnableQuantity ? Total - ReturnedAmount : Money.Round(Total * quantity / Quantity);

    public override string ToString() => Description;
}

/// <summary>Parte de uma venda paga em uma modalidade. É informação do operador: nada é cobrado nem conferido com o banco.</summary>
public sealed class SalePayment
{
    public const int ReferenceMaxLength = 80;
    public const int NotesMaxLength = 200;
    public const int MaxInstallments = 48;

    public int Id { get; set; }

    public int SaleId { get; set; }

    public int Position { get; set; }

    public PaymentMethod Method { get; set; }

    public decimal Amount { get; set; }

    /// <summary>Quanto desta parte o operador informou já ter recebido.</summary>
    public decimal ReceivedAmount { get; set; }

    /// <summary>Parcelas no cartão de crédito.</summary>
    public int? Installments { get; set; }

    /// <summary>Vencimento do boleto ou data combinada.</summary>
    public DateOnly? DueDate { get; set; }

    /// <summary>Identificador do PIX ou do boleto. Nunca o número de um cartão.</summary>
    public string Reference { get; set; } = string.Empty;

    public string Notes { get; set; } = string.Empty;

    public decimal Outstanding => Amount - ReceivedAmount;

    /// <summary>Valor aproximado de cada parcela; o exato é o da operadora.</summary>
    public decimal? InstallmentAmount => Installments is > 1 and { } count ? Money.Round(Amount / count) : null;

    public override string ToString() => $"{Method.ToDisplayName()}: {BrazilianFormat.Money(Amount)}";
}

/// <summary>Devolução de itens de uma venda.</summary>
public sealed class SaleReturn
{
    public int Id { get; set; }

    public Guid PublicId { get; set; } = Guid.NewGuid();

    public int SaleId { get; set; }

    public DateTime ReturnedAtUtc { get; set; }

    public string Reason { get; set; } = string.Empty;

    /// <summary>Valor das mercadorias, pelo preço efetivamente cobrado.</summary>
    public decimal Amount { get; set; }

    /// <summary>Parte que precisou voltar para o cliente; o restante abateu o que ele ainda devia.</summary>
    public decimal RefundAmount { get; set; }

    public string RegisteredBy { get; set; } = string.Empty;

    public List<SaleReturnItem> Items { get; set; } = [];
}

public sealed class SaleReturnItem
{
    public int Id { get; set; }

    public int SaleReturnId { get; set; }

    public int SaleItemId { get; set; }

    public SaleItem? SaleItem { get; set; }

    public decimal Quantity { get; set; }

    public decimal Amount { get; set; }

    /// <summary>A peça voltou sem condição de venda: entra pela devolução e sai em seguida como avaria.</summary>
    public bool IsDamaged { get; set; }
}
