using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Validators;

/// <summary>Regras dos lançamentos manuais de estoque. O saldo disponível é conferido ao gravar.</summary>
public static class StockMovementValidator
{
    /// <summary>Lançamentos que o usuário pode fazer diretamente; os demais nascem de vendas e importações.</summary>
    public static IReadOnlyList<StockMovementKind> ManualKinds { get; } =
    [
        StockMovementKind.Purchase,
        StockMovementKind.InitialStock,
        StockMovementKind.CustomerReturn,
        StockMovementKind.Withdrawal,
        StockMovementKind.Loss,
        StockMovementKind.Damage,
    ];

    public static bool IsExit(StockMovementKind kind) => kind >= StockMovementKind.Sale;

    /// <param name="kind">Tipo do lançamento.</param>
    /// <param name="quantity">Quantidade digitada, sempre positiva; ou a contada, em um ajuste.</param>
    /// <param name="unit">Unidade de medida do produto.</param>
    /// <param name="reason">Motivo.</param>
    /// <param name="notes">Observações.</param>
    /// <param name="document">Número da nota fiscal ou de outro documento.</param>
    /// <param name="unitCost">Custo de cada unidade, nas compras em que foi informado.</param>
    public static IReadOnlyList<ValidationIssue> Validate(
        StockMovementKind kind, decimal quantity, MeasureUnit unit, string reason, string notes, string document = "", decimal? unitCost = null)
    {
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(notes);
        var issues = new List<ValidationIssue>();
        if (kind != StockMovementKind.Adjustment && !ManualKinds.Contains(kind))
        {
            issues.Add(ValidationIssue.Error("stock.kind", "Este tipo de movimentação não pode ser lançado à mão."));
        }

        FieldRules.Quantity(issues, "stock.quantity", "A quantidade", quantity, unit);
        if (quantity == 0 && kind != StockMovementKind.Adjustment)
        {
            issues.Add(ValidationIssue.Error("stock.quantity.zero", "Informe a quantidade."));
        }

        // O motivo é opcional: o tipo do lançamento já diz o essencial, como "Entrada" ou "Perda".
        FieldRules.MaxLength(issues, "stock.reason.length", "O motivo", reason, StockMovement.ReasonMaxLength);
        FieldRules.MaxLength(issues, "stock.notes.length", "As observações", notes, StockMovement.NotesMaxLength);
        FieldRules.MaxLength(issues, "stock.document.length", "O número da nota", document ?? string.Empty, StockMovement.DocumentMaxLength);
        FieldRules.Amount(issues, "stock.cost", "O custo", unitCost, Product.MaxPrice);
        return issues;
    }
}
