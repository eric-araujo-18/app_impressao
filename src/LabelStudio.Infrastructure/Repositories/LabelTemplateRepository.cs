using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="ILabelTemplateRepository"/>
public sealed class LabelTemplateRepository(IDbContextFactory<LabelStudioDbContext> contexts) : ILabelTemplateRepository
{
    public async Task<IReadOnlyList<LabelTemplate>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await WithElements(context)
            .OrderBy(template => EF.Property<string>(template, LabelStudioDbContext.SearchTextColumn))
            .ToListAsync(cancellationToken);
    }

    public async Task<LabelTemplate?> FindAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await WithElements(context).FirstOrDefaultAsync(template => template.Id == id, cancellationToken);
    }

    public async Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.LabelTemplates.CountAsync(cancellationToken);
    }

    public async Task<bool> NameExistsAsync(string name, int exceptId, CancellationToken cancellationToken = default)
    {
        var normalized = SearchText.Normalize(name);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.LabelTemplates.AnyAsync(
            template => template.Id != exceptId
                && EF.Property<string>(template, LabelStudioDbContext.SearchTextColumn) == normalized,
            cancellationToken);
    }

    public async Task SaveAsync(LabelTemplate template, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        foreach (var element in template.Elements)
        {
            element.LabelTemplateId = template.Id;
        }

        if (template.Id == 0)
        {
            context.Add(template);
        }
        else
        {
            await context.LabelElements
                .Where(element => element.LabelTemplateId == template.Id)
                .ExecuteDeleteAsync(cancellationToken);
            context.Entry(template).State = EntityState.Modified;
            context.AddRange(template.Elements);
        }

        context.SetSearchText(template, template.Name);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await context.LabelTemplates.Where(template => template.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    private static IQueryable<LabelTemplate> WithElements(LabelStudioDbContext context) =>
        context.LabelTemplates
            .AsNoTracking()
            .Include(template => template.Elements.OrderBy(element => element.ZIndex));
}
