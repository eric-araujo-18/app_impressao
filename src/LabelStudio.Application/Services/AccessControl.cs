using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace LabelStudio.Application.Services;

/// <summary>Ação recusada por falta de permissão. A interface pede autorização antes, então isto indica uma tela que esqueceu de pedir.</summary>
public sealed class AccessDeniedException(string message) : InvalidOperationException(message);

/// <summary>
/// Quem está usando o aplicativo e o que pode fazer. Enquanto não houver nenhum usuário cadastrado nada é controlado, como sempre foi no
/// LabelStudio; depois do primeiro, toda ação controlada exige um usuário com a permissão, ou a autorização de alguém que a tenha. É
/// controle de operação da loja, não proteção dos arquivos: quem tem acesso à conta do Windows tem acesso ao banco de dados.
/// </summary>
public sealed class AccessControl(IUserRepository users, ISettingsService settings, CurrentUser windowsUser)
{
    public const string DeniedCode = "access.denied";

    private readonly Lock _gate = new();
    private IReadOnlyList<UserAccount> _authorizers = [];
    private volatile bool _isEnforced;

    /// <summary>Alguém entrou ou saiu.</summary>
    public event EventHandler? Changed;

    /// <summary>Quem entrou; nulo no LabelStudio, que não pede senha para abrir.</summary>
    public UserAccount? User { get; private set; }

    /// <summary>Verdadeiro desde que o primeiro usuário foi cadastrado. Usuários nunca são apagados, então isso não volta atrás.</summary>
    public bool IsEnforced => _isEnforced;

    /// <summary>Quem autorizou a ação em andamento, quando foi outra pessoa.</summary>
    public UserAccount? Authorizer => _authorizers.Count > 0 ? _authorizers[^1] : null;

    /// <summary>Nome anotado nos registros: o de quem entrou, ou o usuário do Windows quando não há controle de acesso.</summary>
    public string ActingName => User?.Name ?? windowsUser.Name;

    private IReadOnlyList<AccessRight> EmployeePermissions => settings.Current.Store.EmployeePermissions;

    /// <summary>Confere no banco se o controle de acesso já vale; depois do primeiro usuário, não consulta mais.</summary>
    public async Task<bool> IsEnforcedAsync(CancellationToken cancellationToken = default)
    {
        if (!_isEnforced && await users.AnyAsync(cancellationToken))
        {
            _isEnforced = true;
        }

        return _isEnforced;
    }

    /// <summary>
    /// Diz se a ação pode ser feita agora, pelo usuário ou pela autorização em andamento. Reflete o que <see cref="IsEnforcedAsync"/>
    /// encontrou da última vez.
    /// </summary>
    public bool Has(AccessRight permission) =>
        !_isEnforced
        || AccessRules.Allows(User, permission, EmployeePermissions)
        || _authorizers.Any(authorizer => AccessRules.Allows(authorizer, permission, EmployeePermissions));

    /// <summary>Diz se o próprio usuário que entrou pode fazer a ação, sem contar autorizações.</summary>
    public bool UserHas(AccessRight permission) => !_isEnforced || AccessRules.Allows(User, permission, EmployeePermissions);

    /// <summary>Confere a permissão de uma ação.</summary>
    public async Task<OperationResult> DemandAsync(AccessRight permission, CancellationToken cancellationToken = default) =>
        !await IsEnforcedAsync(cancellationToken) || Has(permission) ? OperationResult.Success : Denied(permission);

    /// <summary>Como <see cref="DemandAsync"/>, para ações que não devolvem resultado.</summary>
    /// <exception cref="AccessDeniedException">Sem a permissão.</exception>
    public async Task EnsureAsync(AccessRight permission, CancellationToken cancellationToken = default)
    {
        if (await DemandAsync(permission, cancellationToken) is { Succeeded: false } denied)
        {
            throw new AccessDeniedException(denied.ErrorMessage);
        }
    }

    public static OperationResult Denied(AccessRight permission) => OperationResult.Failure(
        DeniedCode, $"Esta ação precisa da permissão \"{permission.ToDisplayName()}\". Peça a autorização de quem a tenha.");

    /// <summary>
    /// Vale a autorização de outra pessoa até o fim da ação, inclusive nas janelas que ela abrir. Descarte o resultado ao terminar.
    /// </summary>
    public IDisposable Authorize(UserAccount authorizer)
    {
        ArgumentNullException.ThrowIfNull(authorizer);
        lock (_gate)
        {
            _authorizers = [.. _authorizers, authorizer];
        }

        return new Scope(() =>
        {
            lock (_gate)
            {
                var index = _authorizers.ToList().LastIndexOf(authorizer);
                _authorizers = index < 0 ? _authorizers : [.. _authorizers.Where((_, position) => position != index)];
            }
        });
    }

    /// <summary>Nome para os registros, com quem autorizou quando foi outra pessoa.</summary>
    /// <param name="maxLength">Tamanho do campo onde o nome será gravado.</param>
    public string RecordName(int maxLength)
    {
        var name = Authorizer is { } authorizer && authorizer.Id != User?.Id
            ? $"{ActingName}, autorizado por {authorizer.Name}"
            : ActingName;
        return name.Length <= maxLength ? name : name[..maxLength];
    }

    /// <summary>Relê o usuário que entrou: um administrador pode tê-lo mudado ou desativado no outro computador ou aplicativo.</summary>
    /// <returns>Falso quando ele não pode mais continuar e foi desconectado.</returns>
    public async Task<bool> RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (User is not { } current)
        {
            return true;
        }

        var stored = await users.FindAsync(current.Id, cancellationToken);
        if (stored is not { IsActive: true })
        {
            SignOut();
            return false;
        }

        if (stored.Name != current.Name || stored.Role != current.Role || stored.Login != current.Login)
        {
            User = Strip(stored);
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return true;
    }

    public void SignOut()
    {
        User = null;
        lock (_gate)
        {
            _authorizers = [];
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    internal void SignIn(UserAccount user)
    {
        User = Strip(user);
        _isEnforced = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Cópia sem os resumos de senha, para que eles não fiquem na memória à toa.</summary>
    internal static UserAccount Strip(UserAccount user)
    {
        var copy = user.Clone();
        copy.PasswordHash = string.Empty;
        copy.RecoveryHash = string.Empty;
        return copy;
    }

    private sealed class Scope(Action dispose) : IDisposable
    {
        private Action? _dispose = dispose;

        public void Dispose() => Interlocked.Exchange(ref _dispose, null)?.Invoke();
    }
}
