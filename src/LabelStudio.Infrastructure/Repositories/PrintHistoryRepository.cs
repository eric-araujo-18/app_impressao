using System.Globalization;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="IPrintHistoryRepository"/>
public sealed class PrintHistoryRepository(IDbContextFactory<LabelStudioDbContext> contexts) : IPrintHistoryRepository
{
    public async Task<IReadOnlyList<PrintHistoryEntry>> SearchAsync(
        string? text,
        int limit,
        CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.PrintHistory
            .AsNoTracking()
            .MatchingText(text)
            .OrderByDescending(entry => entry.RequestedAtUtc)
            .ThenByDescending(entry => entry.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(PrintHistoryEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        context.Add(entry);
        context.SetSearchText(
            entry,
            entry.RequestedAtUtc.ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            entry.PrinterName,
            entry.PrinterModel,
            entry.TemplateName,
            entry.Products,
            entry.ResultMessage);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await context.PrintHistory.Where(entry => ids.Contains(entry.Id)).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await context.PrintHistory.ExecuteDeleteAsync(cancellationToken);
    }
}
