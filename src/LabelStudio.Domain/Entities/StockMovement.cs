using LabelStudio.Domain.Enums;

namespace LabelStudio.Domain.Entities;

/// <summary>
/// Mudança no estoque de uma variação. É um registro histórico: nunca é alterado nem apagado, e o próprio banco recusa quem tentar. Erros
/// são corrigidos com um novo ajuste.
/// </summary>
public sealed class StockMovement
{
    public const int ReasonMaxLength = 200;
    public const int NotesMaxLength = 500;
    public const int UserMaxLength = 80;
    public const int DocumentMaxLength = 60;

    public int Id { get; set; }

    public int ProductId { get; set; }

    public Product? Product { get; set; }

    public StockMovementKind Kind { get; set; }

    public MovementOrigin Origin { get; set; } = MovementOrigin.Manual;

    /// <summary>Positiva nas entradas, negativa nas saídas.</summary>
    public decimal Quantity { get; set; }

    /// <summary>Saldo logo depois desta movimentação.</summary>
    public decimal Balance { get; set; }

    public DateTime OccurredAtUtc { get; set; }

    public string Reason { get; set; } = string.Empty;

    public int? SaleId { get; set; }

    public Sale? Sale { get; set; }

    public string Notes { get; set; } = string.Empty;

    /// <summary>Número da nota fiscal ou de outro documento da compra; opcional.</summary>
    public string Document { get; set; } = string.Empty;

    /// <summary>Fornecedor de quem a mercadoria veio, nas entradas por compra; opcional.</summary>
    public int? SupplierId { get; set; }

    public Supplier? Supplier { get; set; }

    /// <summary>Custo de cada unidade nesta compra, quando informado; guarda o histórico de preços do fornecedor.</summary>
    public decimal? UnitCost { get; set; }

    /// <summary>Usuário do Windows que fez o lançamento.</summary>
    public string RegisteredBy { get; set; } = string.Empty;

    public override string ToString() => $"{Kind.ToDisplayName()} de {Services.BrazilianFormat.Quantity(Math.Abs(Quantity))}";
}
