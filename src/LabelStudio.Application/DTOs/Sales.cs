using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.DTOs;

/// <summary>Venda em preparação, como a tela a conhece: preços e saldos são lidos do banco ao concluir.</summary>
public sealed record SaleDraft
{
    /// <summary>Nasce com a tela. Concluir duas vezes a mesma venda devolve a que já foi gravada.</summary>
    public Guid PublicId { get; init; } = Guid.NewGuid();

    public int? CustomerId { get; init; }

    public IReadOnlyList<SaleDraftItem> Items { get; init; } = [];

    /// <summary>Desconto sobre o total, depois dos descontos de cada item.</summary>
    public Discount Discount { get; init; } = Discount.None;

    public IReadOnlyList<SalePayment> Payments { get; init; } = [];

    public string Notes { get; init; } = string.Empty;

    /// <summary>Total que o operador viu. Se um preço mudou nesse meio-tempo, a venda não é gravada sem que ele confira.</summary>
    public decimal ExpectedTotal { get; init; }
}

/// <param name="ProductId">Variação vendida.</param>
/// <param name="Quantity">Quantidade.</param>
/// <param name="Discount">Desconto do operador no item.</param>
/// <param name="IsWholesaleChosen">O operador marcou "Atacado"; sem marcar, o atacado vale só a partir da quantidade mínima do produto.</param>
public sealed record SaleDraftItem(int ProductId, decimal Quantity, Discount Discount, bool IsWholesaleChosen = false);

/// <summary>Cadastro no momento da gravação, lido dentro da transação.</summary>
public sealed record SaleContext(IReadOnlyDictionary<int, Product> Products, Customer? Customer);

/// <summary>Escolha de vendas em listas e relatórios.</summary>
public sealed record SaleFilter
{
    /// <summary>Número da venda ou nome do cliente.</summary>
    public string? Text { get; init; }

    public DateRange Period { get; init; } = new();

    public int? CustomerId { get; init; }

    public int? FamilyId { get; init; }

    public int? CategoryId { get; init; }

    public PaymentMethod? Method { get; init; }

    public PaymentStatus? PaymentStatus { get; init; }

    public SaleStatus? Status { get; init; }
}

/// <summary>Totais de um conjunto de vendas, sem as canceladas e já descontadas as devoluções.</summary>
public sealed record SaleSummary(int Count, decimal Total, decimal Received, decimal Outstanding, decimal Discounts, DateTime? LastSaleAtUtc);
