using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="IUserRepository"/>
public sealed class UserRepository(IDbContextFactory<LabelStudioDbContext> contexts) : IUserRepository
{
    public async Task<bool> AnyAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.UserAccounts.AnyAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<UserAccount>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var users = await context.UserAccounts.AsNoTracking().ToListAsync(cancellationToken);
        return [.. users.OrderByDescending(user => user.IsActive).ThenBy(user => user.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public async Task<UserAccount?> FindAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.UserAccounts.AsNoTracking().FirstOrDefaultAsync(user => user.Id == id, cancellationToken);
    }

    public async Task<UserAccount?> FindByLoginAsync(string login, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.UserAccounts.AsNoTracking().FirstOrDefaultAsync(user => user.Login == login, cancellationToken);
    }

    public async Task<IReadOnlyList<ValidationIssue>> CreateFirstAsync(UserAccount administrator, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(administrator);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await context.UserAccounts.AnyAsync(cancellationToken))
        {
            return [ValidationIssue.Error("user.first.exists", "Já existe um administrador. Entre com o usuário e a senha dele.")];
        }

        context.UserAccounts.Add(administrator);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return [];
    }

    public async Task<IReadOnlyList<ValidationIssue>> SaveAsync(UserAccount user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        if (await context.UserAccounts.AnyAsync(other => other.Login == user.Login && other.Id != user.Id, cancellationToken))
        {
            return [ValidationIssue.Error("user.login.duplicate", $"O nome de usuário \"{user.Login}\" já é de outra pessoa.")];
        }

        if (user.Id == 0)
        {
            context.UserAccounts.Add(user);
        }
        else if (await context.UserAccounts.AnyAsync(other => other.Id == user.Id, cancellationToken))
        {
            context.UserAccounts.Update(user);
        }
        else
        {
            return [ValidationIssue.Error("user.missing", "Este usuário não existe mais.")];
        }

        await context.SaveChangesAsync(cancellationToken);
        if (!await context.UserAccounts.AnyAsync(other => other.Role == UserRole.Administrator && other.IsActive, cancellationToken))
        {
            // A transação é desfeita ao sair sem confirmar.
            return [ValidationIssue.Error("user.admin.last", "A loja precisa ter pelo menos um administrador ativo.")];
        }

        await transaction.CommitAsync(cancellationToken);
        return [];
    }

    public async Task RecordAttemptAsync(UserAccount user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await context.UserAccounts
            .Where(stored => stored.Id == user.Id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(stored => stored.FailedAttempts, user.FailedAttempts)
                    .SetProperty(stored => stored.LockedUntilUtc, user.LockedUntilUtc)
                    .SetProperty(stored => stored.LastSignInAtUtc, user.LastSignInAtUtc),
                cancellationToken);
    }
}
