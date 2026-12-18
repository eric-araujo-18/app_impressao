using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Services;

/// <param name="SaleItemId">Item devolvido.</param>
/// <param name="Quantity">Quantidade devolvida.</param>
/// <param name="IsDamaged">A peça não pode voltar à venda.</param>
public sealed record ReturnLine(int SaleItemId, decimal Quantity, bool IsDamaged = false);

/// <summary>O que uma operação sobre a venda provoca no estoque, ou por que ela não pode ser feita.</summary>
public sealed record SaleChange(IReadOnlyList<StockMovement> Movements, IReadOnlyList<ValidationIssue> Issues)
{
    public static SaleChange Refused(string code, string message) => new([], [ValidationIssue.Error(code, message)]);

    public static SaleChange Done(IReadOnlyList<StockMovement> movements) => new(movements, []);
}

/// <summary>
/// O que pode acontecer com uma venda depois de gravada. Cada operação altera a venda e devolve as movimentações correspondentes; gravar
/// as duas coisas na mesma transação é responsabilidade de quem chama.
/// </summary>
public static class SaleOperations
{
    /// <summary>Baixas de estoque de uma venda nova.</summary>
    public static IReadOnlyList<StockMovement> CreateExits(Sale sale)
    {
        ArgumentNullException.ThrowIfNull(sale);
        return
        [
            .. sale.Items.Select(item =>
                CreateMovement(sale, item, StockMovementKind.Sale, -item.Quantity, sale.SoldAtUtc, sale.RegisteredBy, $"Venda {sale.NumberText}")),
        ];
    }

    /// <summary>Cancela a venda e devolve ao estoque o que ainda não tinha voltado.</summary>
    public static SaleChange Cancel(Sale sale, string reason, DateTime now, string user)
    {
        ArgumentNullException.ThrowIfNull(sale);
        var justification = TextCleaner.Line(reason);
        if (justification.Length == 0)
        {
            return SaleChange.Refused("sale.cancel.reason", "Explique por que a venda está sendo cancelada.");
        }

        if (sale.Status == SaleStatus.Cancelled)
        {
            return SaleChange.Refused("sale.cancel.repeated", "Esta venda já foi cancelada.");
        }

        if (sale.Status == SaleStatus.FullyReturned)
        {
            return SaleChange.Refused("sale.cancel.returned", "Todos os itens desta venda já foram devolvidos; não há o que cancelar.");
        }

        List<StockMovement> movements =
        [
            .. sale.Items
                .Where(item => item.ReturnableQuantity > 0)
                .Select(item => CreateMovement(sale, item, StockMovementKind.SaleCancellation, item.ReturnableQuantity, now, user, justification)),
        ];
        sale.RefundedTotal += sale.NetReceived;
        sale.Status = SaleStatus.Cancelled;
        sale.CancelledAtUtc = now;
        sale.CancelledBy = user;
        sale.CancellationReason = Limit(justification, Sale.ReasonMaxLength);
        sale.UpdatePaymentStatus();
        return SaleChange.Done(movements);
    }

    /// <summary>Registra a devolução de itens, no todo ou em parte.</summary>
    public static SaleChange Return(Sale sale, IReadOnlyList<ReturnLine> lines, string reason, DateTime now, string user)
    {
        ArgumentNullException.ThrowIfNull(sale);
        ArgumentNullException.ThrowIfNull(lines);
        var justification = TextCleaner.Line(reason);
        var chosen = lines.Where(line => line.Quantity != 0).ToList();
        if (Validate(sale, chosen, justification) is { } refusal)
        {
            return refusal;
        }

        var movements = new List<StockMovement>();
        var saleReturn = new SaleReturn { ReturnedAtUtc = now, Reason = Limit(justification, Sale.ReasonMaxLength), RegisteredBy = user };
        foreach (var line in chosen)
        {
            var item = sale.Items.Single(candidate => candidate.Id == line.SaleItemId);
            var amount = item.GetReturnAmount(line.Quantity);
            item.ReturnedQuantity += line.Quantity;
            item.ReturnedAmount += amount;
            saleReturn.Items.Add(new SaleReturnItem { SaleItemId = item.Id, Quantity = line.Quantity, Amount = amount, IsDamaged = line.IsDamaged });
            movements.Add(CreateMovement(sale, item, StockMovementKind.CustomerReturn, line.Quantity, now, user, justification));
            if (line.IsDamaged)
            {
                movements.Add(CreateMovement(sale, item, StockMovementKind.Damage, -line.Quantity, now, user, $"Devolvido com avaria: {justification}"));
            }
        }

        saleReturn.Amount = saleReturn.Items.Sum(item => item.Amount);
        sale.Returns.Add(saleReturn);
        sale.ReturnedTotal += saleReturn.Amount;
        sale.Status = sale.Items.All(item => item.ReturnableQuantity == 0) ? SaleStatus.FullyReturned : SaleStatus.PartiallyReturned;

        // Só volta dinheiro se o cliente já tinha pago mais do que a venda passou a valer; o resto apenas abate a dívida.
        saleReturn.RefundAmount = Math.Max(0, sale.NetReceived - sale.NetTotal);
        sale.RefundedTotal += saleReturn.RefundAmount;
        sale.UpdatePaymentStatus();
        return SaleChange.Done(movements);
    }

    /// <summary>Atualiza quanto o operador informa já ter recebido de uma parte do pagamento.</summary>
    public static SaleChange SetReceived(Sale sale, int paymentId, decimal receivedAmount)
    {
        ArgumentNullException.ThrowIfNull(sale);
        if (sale.Status == SaleStatus.Cancelled)
        {
            return SaleChange.Refused("sale.receive.cancelled", "Esta venda foi cancelada.");
        }

        if (sale.Payments.FirstOrDefault(candidate => candidate.Id == paymentId) is not { } payment)
        {
            return SaleChange.Refused("sale.receive.missing", "Esta parte do pagamento não existe mais.");
        }

        var amount = Money.Round(receivedAmount);
        if (amount < 0 || amount > payment.Amount)
        {
            return SaleChange.Refused("sale.receive.range", $"Informe um valor entre R$ 0,00 e {BrazilianFormat.Money(payment.Amount)}.");
        }

        if (sale.NetReceived - payment.ReceivedAmount + amount > sale.NetTotal)
        {
            return SaleChange.Refused(
                "sale.receive.returned",
                $"Com as devoluções, a venda passou a valer {BrazilianFormat.Money(sale.NetTotal)}. O recebido não pode passar desse valor.");
        }

        payment.ReceivedAmount = amount;
        sale.UpdatePaymentStatus();
        return SaleChange.Done([]);
    }

    private static SaleChange? Validate(Sale sale, List<ReturnLine> lines, string reason)
    {
        if (sale.Status == SaleStatus.Cancelled)
        {
            return SaleChange.Refused("sale.return.cancelled", "Esta venda foi cancelada e os itens já voltaram ao estoque.");
        }

        if (lines.Count == 0)
        {
            return SaleChange.Refused("sale.return.empty", "Informe a quantidade devolvida de pelo menos um item.");
        }

        if (reason.Length == 0)
        {
            return SaleChange.Refused("sale.return.reason", "Informe o motivo da devolução.");
        }

        if (lines.DistinctBy(line => line.SaleItemId).Count() != lines.Count)
        {
            return SaleChange.Refused("sale.return.repeated", "O mesmo item aparece mais de uma vez na devolução.");
        }

        foreach (var line in lines)
        {
            var item = sale.Items.FirstOrDefault(candidate => candidate.Id == line.SaleItemId);
            if (item is null)
            {
                return SaleChange.Refused("sale.return.missing", "Um dos itens não pertence a esta venda.");
            }

            if (line.Quantity < 0 || line.Quantity > item.ReturnableQuantity)
            {
                return SaleChange.Refused(
                    "sale.return.quantity",
                    $"De \"{item.Description}\" podem ser devolvidos no máximo {BrazilianFormat.Quantity(item.ReturnableQuantity)}.");
            }

            if (decimal.Round(line.Quantity, item.Unit.AllowsFractions() ? 3 : 0) != line.Quantity)
            {
                return SaleChange.Refused("sale.return.fraction", $"Confira a quantidade devolvida de \"{item.Description}\".");
            }
        }

        return null;
    }

    private static StockMovement CreateMovement(
        Sale sale, SaleItem item, StockMovementKind kind, decimal quantity, DateTime now, string user, string reason) => new()
        {
            ProductId = item.ProductId,
            Kind = kind,
            Origin = MovementOrigin.Sale,
            Quantity = quantity,
            OccurredAtUtc = now,
            Reason = Limit(reason, StockMovement.ReasonMaxLength),
            SaleId = sale.Id == 0 ? null : sale.Id,
            RegisteredBy = user,
        };

    private static string Limit(string text, int maxLength) => text.Length > maxLength ? text[..maxLength] : text;
}
