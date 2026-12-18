using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Persistence;

/// <summary>
/// Único lugar que muda o saldo de um produto, sempre junto com a movimentação que o explica. Precisa ser chamado dentro de uma
/// transação: ela começa bloqueando outras gravações, inclusive as do outro aplicativo, portanto o saldo lido aqui é o verdadeiro.
/// </summary>
internal static class StockLedger
{
    public const string ShortageIssue = "stock.shortage";

    /// <returns>Problemas que impedem o lançamento; nesse caso nada é gravado e a transação deve ser desfeita.</returns>
    public static async Task<IReadOnlyList<ValidationIssue>> ApplyAsync(
        LabelStudioDbContext context,
        IReadOnlyCollection<StockMovement> movements,
        bool allowsNegative,
        CancellationToken cancellationToken)
    {
        var ids = movements.Select(movement => movement.ProductId).Distinct().ToList();
        var products = await context.Products
            .AsNoTracking()
            .Where(product => ids.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);
        if (products.Count != ids.Count)
        {
            return [ValidationIssue.Error("stock.missing", "Um dos produtos não existe mais.")];
        }

        var issues = new List<ValidationIssue>();
        foreach (var group in movements.GroupBy(movement => movement.ProductId))
        {
            var product = products[group.Key];
            var balance = product.Stock;
            foreach (var movement in group)
            {
                balance += movement.Quantity;
                movement.Balance = balance;
            }

            // Uma entrada em um saldo já negativo é sempre bem-vinda, mesmo que não o zere.
            if (balance < 0 && balance < product.Stock && !allowsNegative)
            {
                var requested = BrazilianFormat.Quantity(product.Stock - balance);
                issues.Add(ValidationIssue.Error(
                    ShortageIssue,
                    $"Estoque insuficiente de \"{product.FullName}\": há {BrazilianFormat.Quantity(product.Stock)} e foram pedidos {requested}."));
            }
            else if (Math.Abs(balance) > ProductFamily.MaxQuantity)
            {
                issues.Add(ValidationIssue.Error("stock.limit", $"O saldo de \"{product.FullName}\" passaria do limite aceito."));
            }
            else
            {
                await context.Products
                    .Where(candidate => candidate.Id == product.Id)
                    .ExecuteUpdateAsync(update => update.SetProperty(candidate => candidate.Stock, balance), cancellationToken);
            }
        }

        if (issues.Count == 0)
        {
            context.AddRange(movements);
            await context.SaveChangesAsync(cancellationToken);
        }

        return issues;
    }
}
