using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="ICashRepository"/>
public sealed class CashRepository(IDbContextFactory<LabelStudioDbContext> contexts) : ICashRepository
{
    private const string AlreadyOpenCode = "cash.open.repeated";
    private const string AlreadyOpenMessage = "O caixa já foi aberto, talvez em outro computador. Feche-o antes de abrir outro.";

    public async Task<CashSession?> GetOpenAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await WithEntries(context.CashSessions.AsNoTracking())
            .Where(session => session.ClosedAtUtc == null)
            .OrderByDescending(session => session.Number)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<CashSession?> GetLastClosedAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.CashSessions.AsNoTracking()
            .Where(session => session.ClosedAtUtc != null)
            .OrderByDescending(session => session.Number)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<CashSession?> FindAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await WithEntries(context.CashSessions.AsNoTracking()).FirstOrDefaultAsync(session => session.Id == id, cancellationToken);
    }

    public async Task<PagedResult<CashSession>> GetHistoryAsync(
        PageRequest page, DateTime? fromUtc = null, DateTime? toUtc = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var query = context.CashSessions.AsNoTracking()
            .Where(session => (fromUtc == null || session.OpenedAtUtc >= fromUtc) && (toUtc == null || session.OpenedAtUtc < toUtc));
        var items = await WithEntries(query)
            .OrderByDescending(session => session.Number)
            .Skip(page.Skip)
            .Take(page.Size)
            .ToListAsync(cancellationToken);
        return new PagedResult<CashSession>(items, await query.CountAsync(cancellationToken));
    }

    public async Task<OperationResult<CashSession>> OpenAsync(CashSession session, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await context.CashSessions.AnyAsync(candidate => candidate.ClosedAtUtc == null, cancellationToken))
        {
            return Operation.Failure<CashSession>(AlreadyOpenCode, AlreadyOpenMessage);
        }

        session.Number = await NumberSequences.NextAsync(context, NumberSequence.CashSession, cancellationToken);
        context.Add(session);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsDuplicate(exception))
        {
            return Operation.Failure<CashSession>(AlreadyOpenCode, AlreadyOpenMessage);
        }

        await transaction.CommitAsync(cancellationToken);
        return Operation.Success((await FindAsync(session.Id, cancellationToken))!);
    }

    public async Task<OperationResult<CashSession>> AddEntryAsync(CashEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (!await context.CashSessions.AnyAsync(session => session.Id == entry.CashSessionId && session.ClosedAtUtc == null, cancellationToken))
        {
            return Closed();
        }

        context.Add(entry);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Operation.Success((await FindAsync(entry.CashSessionId, cancellationToken))!);
    }

    public async Task<OperationResult<CashSession>> CloseAsync(int id, Action<CashSession> close, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(close);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var session = await context.CashSessions.FirstOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (session is not { IsOpen: true })
        {
            return Closed();
        }

        close(session);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Operation.Success((await FindAsync(id, cancellationToken))!);
    }

    private static OperationResult<CashSession> Closed() =>
        Operation.Failure<CashSession>("cash.closed", "Este caixa já foi fechado, talvez em outro computador.");

    private static IQueryable<CashSession> WithEntries(IQueryable<CashSession> sessions) =>
        sessions.Include(session => session.Entries.OrderBy(entry => entry.OccurredAtUtc).ThenBy(entry => entry.Id));
}
