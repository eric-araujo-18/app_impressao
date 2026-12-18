using LabelStudio.Domain.Entities;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Interfaces.Persistence;

/// <summary>Usuários do StockManager.</summary>
public interface IUserRepository
{
    /// <summary>Verdadeiro quando existe ao menos um usuário: a partir daí, o controle de acesso vale nos dois aplicativos.</summary>
    Task<bool> AnyAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<UserAccount>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<UserAccount?> FindAsync(int id, CancellationToken cancellationToken = default);

    Task<UserAccount?> FindByLoginAsync(string login, CancellationToken cancellationToken = default);

    /// <summary>Inclui o primeiro administrador; recusa se outro usuário já tiver sido criado, mesmo pelo outro aplicativo.</summary>
    Task<IReadOnlyList<ValidationIssue>> CreateFirstAsync(UserAccount administrator, CancellationToken cancellationToken = default);

    /// <summary>Inclui ou altera. Recusa nome de usuário repetido e qualquer mudança que deixe a loja sem administrador ativo.</summary>
    Task<IReadOnlyList<ValidationIssue>> SaveAsync(UserAccount user, CancellationToken cancellationToken = default);

    /// <summary>Grava só o resultado de uma tentativa de entrada: erros seguidos, bloqueio e último acesso.</summary>
    Task RecordAttemptAsync(UserAccount user, CancellationToken cancellationToken = default);
}
