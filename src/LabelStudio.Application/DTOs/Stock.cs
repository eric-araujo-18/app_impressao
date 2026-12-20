using LabelStudio.Domain.Enums;

namespace LabelStudio.Application.DTOs;

/// <summary>Escolha de movimentações de estoque.</summary>
public sealed record MovementFilter
{
    /// <summary>Produto, variação ou código.</summary>
    public string? Text { get; init; }

    public int? ProductId { get; init; }

    public int? FamilyId { get; init; }

    public StockMovementKind? Kind { get; init; }

    /// <summary>Fornecedor das entradas por compra.</summary>
    public int? SupplierId { get; init; }

    public DateRange Period { get; init; } = new();
}

/// <param name="ProductId">Variação movimentada.</param>
/// <param name="Kind">Um dos tipos manuais.</param>
/// <param name="Quantity">Sempre positiva: o tipo diz se entra ou sai.</param>
/// <param name="Reason">Motivo; opcional, porque o tipo já diz o essencial.</param>
/// <param name="Notes">Observações.</param>
/// <param name="Document">Número da nota fiscal ou de outro documento da compra.</param>
/// <param name="SupplierId">Fornecedor de quem a mercadoria veio; só nas compras.</param>
/// <param name="UnitCost">Custo de cada unidade nesta compra, quando informado.</param>
public sealed record StockEntry(
    int ProductId,
    StockMovementKind Kind,
    decimal Quantity,
    string Reason,
    string Notes = "",
    string Document = "",
    int? SupplierId = null,
    decimal? UnitCost = null);

/// <summary>Números de uma categoria. O valor estimado não é um resultado contábil.</summary>
/// <param name="CategoryId">Nulo reúne os produtos sem categoria.</param>
/// <param name="Products">Produtos ativos.</param>
/// <param name="Variations">Variações ativas.</param>
/// <param name="Stock">Soma dos saldos.</param>
/// <param name="CostValue">Saldo pelo custo.</param>
/// <param name="SaleValue">Saldo pelo preço de venda.</param>
public sealed record CategorySummary(int? CategoryId, int Products, int Variations, decimal Stock, decimal CostValue, decimal SaleValue);
