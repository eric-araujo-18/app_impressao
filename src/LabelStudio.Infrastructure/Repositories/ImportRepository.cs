using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="IImportRepository"/>
public sealed class ImportRepository(IDbContextFactory<LabelStudioDbContext> contexts) : IImportRepository
{
    /// <summary>
    /// Usa as mesmas conferências da gravação de cada cadastro: versão dos produtos, códigos exclusivos, CPF e CNPJ sem repetição e nomes de
    /// categoria. Um problema em qualquer item desfaz tudo.
    /// </summary>
    public async Task<IReadOnlyList<ValidationIssue>> SaveAsync(ImportBatch batch, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var created = new Dictionary<string, int>();
        foreach (var item in batch.Categories)
        {
            var category = item.Category;
            if (item.ParentKey is { } parentKey)
            {
                category.ParentId = created[parentKey];
            }

            if (await CategoryRepository.WriteAsync(context, category, cancellationToken) is { } issue)
            {
                return [issue with { Message = $"Categoria \"{category.Name}\": {issue.Message}" }];
            }

            created[item.Key] = category.Id;
        }

        foreach (var item in batch.Families)
        {
            var save = item.Save;
            if (item.CategoryKey is { } categoryKey)
            {
                save = save with { Family = save.Family.Clone() };
                save.Family.CategoryId = created[categoryKey];
            }

            var result = await new CatalogWriter(context).WriteAsync(save, cancellationToken);
            if (result.Issues.HasErrors())
            {
                return [.. result.Issues.Select(issue => issue with { Message = $"{save.Family.Name}: {issue.Message}" })];
            }
        }

        foreach (var customer in batch.Customers)
        {
            var issues = await CustomerRepository.WriteAsync(context, customer.Clone(), cancellationToken);
            if (issues.HasErrors())
            {
                return [.. issues.Select(issue => issue with { Message = $"{customer.Name}: {issue.Message}" })];
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return [];
    }
}
