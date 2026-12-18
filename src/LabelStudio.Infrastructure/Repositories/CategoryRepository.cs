using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Persistence;
using LabelStudio.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="ICategoryRepository"/>
public sealed class CategoryRepository(IDbContextFactory<LabelStudioDbContext> contexts) : ICategoryRepository
{
    public async Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var categories = await context.Categories.AsNoTracking().Include(category => category.Parent).ToListAsync(cancellationToken);
        return
        [
            .. categories
                .OrderBy(category => (category.Parent ?? category).Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(category => category.ParentId ?? category.Id)
                .ThenBy(category => category.ParentId is not null)
                .ThenBy(category => category.Name, StringComparer.CurrentCultureIgnoreCase),
        ];
    }

    public async Task<IReadOnlyList<CategorySummary>> GetSummariesAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);

        // Saldos negativos são pendências de contagem, não mercadoria: não reduzem o valor do estoque.
        var rows = await context.Database.SqlQuery<SummaryRow>(
            $"""
            SELECT f."CategoryId" AS "CategoryId", COUNT(DISTINCT f."Id") AS "Products", COUNT(*) AS "Variations",
                SUM(p."StockThousandths") AS "Stock",
                SUM(MAX(p."StockThousandths", 0) * COALESCE(p."CostCents", 0)) AS "Cost",
                SUM(MAX(p."StockThousandths", 0) * COALESCE(p."PriceCents", 0)) AS "Sale"
            FROM "ProductFamilies" AS f INNER JOIN "Products" AS p ON p."FamilyId" = f."Id"
            WHERE f."IsActive" AND p."IsActive"
            GROUP BY f."CategoryId"
            """).ToListAsync(cancellationToken);
        return
        [
            .. rows.Select(row => new CategorySummary(
                row.CategoryId, row.Products, row.Variations, StoreAmounts.ToQuantity(row.Stock), StoreAmounts.ToValue(row.Cost), StoreAmounts.ToValue(row.Sale))),
        ];
    }

    public async Task<IReadOnlyList<ValidationIssue>> SaveAsync(Category category, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(category);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await WriteAsync(context, category, cancellationToken) is { } issue)
        {
            return [issue];
        }

        await transaction.CommitAsync(cancellationToken);
        return [];
    }

    public async Task<IReadOnlyList<ValidationIssue>> DeleteAsync(
        int id, int? moveProductsTo, DateTime now, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await context.Categories.AnyAsync(category => category.ParentId == id, cancellationToken))
        {
            return [ValidationIssue.Error("category.delete.children", "Exclua antes as subcategorias desta categoria ou passe-as para outra.")];
        }

        if (moveProductsTo == id
            || (moveProductsTo is { } target && !await context.Categories.AnyAsync(category => category.Id == target, cancellationToken)))
        {
            return [ValidationIssue.Error("category.delete.target", "Escolha outra categoria para receber os produtos.")];
        }

        await context.ProductFamilies
            .Where(family => family.CategoryId == id)
            .ExecuteUpdateAsync(
                update => update
                    .SetProperty(family => family.CategoryId, moveProductsTo)
                    .SetProperty(family => family.UpdatedAtUtc, now)
                    .SetProperty(family => family.Version, family => family.Version + 1),
                cancellationToken);
        await context.Categories.Where(category => category.Id == id).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return [];
    }

    /// <summary>Confere e grava dentro de uma transação já aberta.</summary>
    /// <returns>O problema que impediu a gravação, ou nulo.</returns>
    internal static async Task<ValidationIssue?> WriteAsync(LabelStudioDbContext context, Category category, CancellationToken cancellationToken)
    {
        if (await CheckAsync(context, category, cancellationToken) is { } issue)
        {
            return issue;
        }

        category.Parent = null;
        context.Update(category);
        context.SetSearchText(category, category.Name);
        await context.SaveChangesAsync(cancellationToken);
        context.ChangeTracker.Clear();
        return null;
    }

    private static async Task<ValidationIssue?> CheckAsync(LabelStudioDbContext context, Category category, CancellationToken cancellationToken)
    {
        if (category.Id != 0 && !await context.Categories.AnyAsync(stored => stored.Id == category.Id, cancellationToken))
        {
            return ValidationIssue.Error("category.missing", "Esta categoria não existe mais.");
        }

        if (category.ParentId is { } parentId)
        {
            if (!await context.Categories.AnyAsync(parent => parent.Id == parentId && parent.ParentId == null, cancellationToken))
            {
                return ValidationIssue.Error("category.parent.level", "Uma subcategoria precisa pertencer a uma categoria principal.");
            }

            if (category.Id != 0 && await context.Categories.AnyAsync(child => child.ParentId == category.Id, cancellationToken))
            {
                return ValidationIssue.Error(
                    "category.parent.children", "Esta categoria tem subcategorias e, por isso, não pode virar subcategoria de outra.");
            }
        }

        var name = SearchText.Normalize(category.Name);
        var isRepeated = await context.Categories.AnyAsync(
            other => other.Id != category.Id
                && other.ParentId == category.ParentId
                && EF.Property<string>(other, LabelStudioDbContext.SearchTextColumn) == name,
            cancellationToken);
        return isRepeated ? ValidationIssue.Error("category.name.duplicate", "Já existe uma categoria com esse nome.") : null;
    }

    private sealed record SummaryRow(int? CategoryId, int Products, int Variations, long Stock, long Cost, long Sale);
}

/// <summary>Converte os inteiros das consultas em SQL para quantidades e valores.</summary>
internal static class StoreAmounts
{
    public static decimal ToQuantity(long thousandths) => (decimal)thousandths / ColumnConversions.ThousandthsPerUnit;

    public static decimal ToMoney(long cents) => (decimal)cents / ColumnConversions.CentsPerUnit;

    /// <summary>Quantidade em milésimos multiplicada por preço em centavos, arredondada para centavos.</summary>
    public static decimal ToValue(long thousandthsTimesCents) =>
        Domain.Services.Money.Round((decimal)thousandthsTimesCents / (ColumnConversions.ThousandthsPerUnit * ColumnConversions.CentsPerUnit));
}
