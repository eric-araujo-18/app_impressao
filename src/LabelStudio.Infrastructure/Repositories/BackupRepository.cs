using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="IBackupRepository"/>
public sealed class BackupRepository(IDbContextFactory<LabelStudioDbContext> contexts) : IBackupRepository
{
    public async Task<IReadOnlyList<BackupRecord>> GetRecentAsync(int count, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.BackupRecords.AsNoTracking()
            .OrderByDescending(record => record.CreatedAtUtc)
            .ThenByDescending(record => record.Id)
            .Take(count)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BackupRecord>> GetAllAsync(
        BackupKind kind, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.BackupRecords.AsNoTracking()
            .Where(record => record.Kind == kind)
            .OrderByDescending(record => record.CreatedAtUtc)
            .ThenByDescending(record => record.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<BackupRecord?> FindLastAsync(
        BackupKind kind, bool succeeded, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.BackupRecords.AsNoTracking()
            .Where(record => record.Kind == kind && record.Succeeded == succeeded)
            .OrderByDescending(record => record.CreatedAtUtc)
            .ThenByDescending(record => record.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task AddAsync(BackupRecord record, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(record);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        context.BackupRecords.Add(record);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ids);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await context.BackupRecords.Where(record => ids.Contains(record.Id)).ExecuteDeleteAsync(cancellationToken);
    }
}
