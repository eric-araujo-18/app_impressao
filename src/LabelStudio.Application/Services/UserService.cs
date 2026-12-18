using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>Dados de uma conta nova, como digitados.</summary>
public sealed record NewAccount(string Name, string Login, string Password, string Confirmation);

/// <summary>Contas de usuário, entrada com senha e autorizações.</summary>
public interface IUserService
{
    Task<bool> HasAccountsAsync(CancellationToken cancellationToken = default);

    /// <summary>Cria o primeiro administrador, já conectado.</summary>
    /// <returns>O código de recuperação, para ser anotado.</returns>
    Task<OperationResult<string>> CreateAdministratorAsync(NewAccount account, CancellationToken cancellationToken = default);

    Task<OperationResult<UserAccount>> SignInAsync(string login, string password, CancellationToken cancellationToken = default);

    /// <summary>Confere a senha de quem está autorizando uma ação, sem trocar o usuário conectado.</summary>
    Task<OperationResult<UserAccount>> VerifyAsync(
        string login, string password, AccessRight permission, CancellationToken cancellationToken = default);

    /// <summary>Troca a senha esquecida de um administrador pelo código de recuperação e entra com ela.</summary>
    /// <returns>O novo código de recuperação: o usado deixa de valer.</returns>
    Task<OperationResult<string>> RecoverAsync(
        string login, string code, string password, string confirmation, CancellationToken cancellationToken = default);

    /// <summary>Troca a senha de quem está conectado.</summary>
    Task<OperationResult> ChangePasswordAsync(
        string currentPassword, string password, string confirmation, CancellationToken cancellationToken = default);

    /// <summary>Cria um novo código de recuperação para o administrador conectado; o anterior deixa de valer.</summary>
    Task<OperationResult<string>> CreateRecoveryCodeAsync(CancellationToken cancellationToken = default);

    void SignOut();

    /// <summary>Todos os usuários, ativos ou não. Somente para quem administra usuários.</summary>
    Task<IReadOnlyList<UserAccount>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Inclui ou altera um usuário. A senha é obrigatória para os novos; nos demais, em branco mantém a atual.</summary>
    Task<OperationResult<UserAccount>> SaveAsync(
        UserAccount user, string password = "", string confirmation = "", CancellationToken cancellationToken = default);

    /// <summary>Define o que os funcionários podem fazer sem pedir autorização.</summary>
    Task<OperationResult> SetEmployeePermissionsAsync(IReadOnlyCollection<AccessRight> permissions, CancellationToken cancellationToken = default);

    /// <summary>Define depois de quantos minutos sem uso o StockManager bloqueia a janela; zero desliga o bloqueio.</summary>
    Task<OperationResult> SetLockAfterMinutesAsync(int minutes, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IUserService"/>
public sealed class UserService(IUserRepository users, AccessControl access, ISettingsService settings, TimeProvider clock) : IUserService
{
    private const string InvalidCode = "user.signin.invalid";

    /// <summary>Resumo usado quando o usuário não existe, para que a resposta demore o mesmo que a de uma senha errada.</summary>
    private static readonly Lazy<string> DecoyHash = new(() => PasswordHash.Create(Guid.NewGuid().ToString()));

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public Task<bool> HasAccountsAsync(CancellationToken cancellationToken = default) => access.IsEnforcedAsync(cancellationToken);

    public async Task<OperationResult<string>> CreateAdministratorAsync(NewAccount account, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);
        var user = new UserAccount { Name = account.Name, Login = account.Login, Role = UserRole.Administrator };
        user.Normalize();
        var issues = Validate(user, account.Password, account.Confirmation, isPasswordRequired: true);
        if (issues.HasErrors())
        {
            return Operation.Failure<string>(issues);
        }

        var code = RecoveryCode.Create();
        user.PasswordHash = PasswordHash.Create(account.Password);
        user.RecoveryHash = PasswordHash.Create(RecoveryCode.Normalize(code));
        user.CreatedAtUtc = user.UpdatedAtUtc = Now;
        user.LastSignInAtUtc = Now;
        var created = await users.CreateFirstAsync(user, cancellationToken);
        if (created.HasErrors())
        {
            return Operation.Failure<string>(created);
        }

        access.SignIn(user);
        return Operation.Success(code);
    }

    public async Task<OperationResult<UserAccount>> SignInAsync(string login, string password, CancellationToken cancellationToken = default)
    {
        var checkedUser = await CheckPasswordAsync(login, password, cancellationToken);
        if (!checkedUser.Succeeded)
        {
            return checkedUser;
        }

        var user = checkedUser.Value!;
        user.LastSignInAtUtc = Now;
        await users.RecordAttemptAsync(user, cancellationToken);
        access.SignIn(user);
        return Operation.Success(AccessControl.Strip(user));
    }

    public async Task<OperationResult<UserAccount>> VerifyAsync(
        string login, string password, AccessRight permission, CancellationToken cancellationToken = default)
    {
        var checkedUser = await CheckPasswordAsync(login, password, cancellationToken);
        if (!checkedUser.Succeeded)
        {
            return checkedUser;
        }

        var user = checkedUser.Value!;
        await users.RecordAttemptAsync(user, cancellationToken);
        return AccessRules.Allows(user, permission, settings.Current.Store.EmployeePermissions)
            ? Operation.Success(AccessControl.Strip(user))
            : Operation.Failure<UserAccount>("user.authorize.permission", $"{user.Name} também não tem permissão para esta ação.");
    }

    public async Task<OperationResult<string>> RecoverAsync(
        string login, string code, string password, string confirmation, CancellationToken cancellationToken = default)
    {
        var user = await users.FindByLoginAsync(UserAccount.NormalizeLogin(login), cancellationToken);
        if (user is null || !user.IsAdministrator || user.RecoveryHash.Length == 0)
        {
            PasswordHash.Matches(code ?? string.Empty, DecoyHash.Value);
            return Operation.Failure<string>("user.recovery.invalid", "Usuário ou código de recuperação incorretos.");
        }

        if (GetWait(user) is { } wait)
        {
            return Operation.Failure<string>("user.signin.locked", wait);
        }

        if (!PasswordHash.Matches(RecoveryCode.Normalize(code), user.RecoveryHash))
        {
            return Operation.Failure<string>(await FailAsync(user, "Usuário ou código de recuperação incorretos.", "user.recovery.invalid", cancellationToken));
        }

        var issues = UserAccountValidator.ValidatePassword(password ?? string.Empty, confirmation ?? string.Empty, user.Login);
        if (issues.HasErrors())
        {
            return Operation.Failure<string>(issues);
        }

        var newCode = RecoveryCode.Create();
        user.PasswordHash = PasswordHash.Create(password!);
        user.RecoveryHash = PasswordHash.Create(RecoveryCode.Normalize(newCode));
        user.IsActive = true;
        user.FailedAttempts = 0;
        user.LockedUntilUtc = null;
        user.LastSignInAtUtc = user.UpdatedAtUtc = Now;
        issues = await users.SaveAsync(user, cancellationToken);
        if (issues.HasErrors())
        {
            return Operation.Failure<string>(issues);
        }

        access.SignIn(user);
        return Operation.Success(newCode);
    }

    public async Task<OperationResult> ChangePasswordAsync(
        string currentPassword, string password, string confirmation, CancellationToken cancellationToken = default)
    {
        if (access.User is not { } signedIn)
        {
            return OperationResult.Failure("user.signin.required", "Entre com o seu usuário para trocar a senha.");
        }

        var checkedUser = await CheckPasswordAsync(signedIn.Login, currentPassword, cancellationToken);
        if (!checkedUser.Succeeded)
        {
            return OperationResult.Failure(checkedUser.Issues.Select(issue => issue.Code == InvalidCode
                ? ValidationIssue.Error("user.password.current", "A senha atual não confere.")
                : issue).ToList());
        }

        var user = checkedUser.Value!;
        var issues = UserAccountValidator.ValidatePassword(password ?? string.Empty, confirmation ?? string.Empty, user.Login);
        if (!issues.HasErrors())
        {
            user.PasswordHash = PasswordHash.Create(password!);
            user.UpdatedAtUtc = Now;
            issues = await users.SaveAsync(user, cancellationToken);
        }

        return issues.HasErrors() ? OperationResult.Failure(issues) : OperationResult.Success;
    }

    public async Task<OperationResult<string>> CreateRecoveryCodeAsync(CancellationToken cancellationToken = default)
    {
        if (access.User is not { IsAdministrator: true } signedIn || await users.FindAsync(signedIn.Id, cancellationToken) is not { } user)
        {
            return Operation.Failure<string>("user.recovery.admin", "Só administradores têm código de recuperação.");
        }

        var code = RecoveryCode.Create();
        user.RecoveryHash = PasswordHash.Create(RecoveryCode.Normalize(code));
        user.UpdatedAtUtc = Now;
        var issues = await users.SaveAsync(user, cancellationToken);
        return issues.HasErrors() ? Operation.Failure<string>(issues) : Operation.Success(code);
    }

    public void SignOut() => access.SignOut();

    public async Task<IReadOnlyList<UserAccount>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(AccessRight.ManageUsers, cancellationToken);
        return [.. (await users.GetAllAsync(cancellationToken)).Select(AccessControl.Strip)];
    }

    public async Task<OperationResult<UserAccount>> SaveAsync(
        UserAccount user, string password = "", string confirmation = "", CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (await access.DemandAsync(AccessRight.ManageUsers, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<UserAccount>(denied.Issues);
        }

        UserAccount stored;
        if (user.Id == 0)
        {
            stored = new UserAccount { CreatedAtUtc = Now };
        }
        else if (await users.FindAsync(user.Id, cancellationToken) is { } existing)
        {
            stored = existing;
        }
        else
        {
            return Operation.Failure<UserAccount>("user.missing", "Este usuário não existe mais.");
        }

        // Só os campos editáveis vêm da tela; os resumos de senha nunca.
        var isSelf = stored.Id != 0 && stored.Id == access.User?.Id;
        stored.Name = user.Name;
        stored.Login = user.Login;
        stored.Role = user.Role;
        stored.IsActive = user.IsActive;
        stored.Normalize();
        var issues = Validate(stored, password ?? string.Empty, confirmation ?? string.Empty, isPasswordRequired: stored.Id == 0);
        if (isSelf && (!stored.IsActive || !stored.IsAdministrator))
        {
            issues = [.. issues, ValidationIssue.Error("user.self", "Você não pode desativar a própria conta nem deixar de ser administrador.")];
        }

        if (issues.HasErrors())
        {
            return Operation.Failure<UserAccount>(issues);
        }

        if (!string.IsNullOrEmpty(password))
        {
            stored.PasswordHash = PasswordHash.Create(password);
        }

        if (!stored.IsAdministrator)
        {
            stored.RecoveryHash = string.Empty;
        }

        // Salvar também desfaz o bloqueio por senhas erradas: é assim que um administrador libera alguém.
        stored.FailedAttempts = 0;
        stored.LockedUntilUtc = null;
        stored.UpdatedAtUtc = Now;
        var saved = await users.SaveAsync(stored, cancellationToken);
        if (saved.HasErrors())
        {
            return Operation.Failure<UserAccount>(saved);
        }

        if (isSelf)
        {
            await access.RefreshAsync(cancellationToken);
        }

        return Operation.Success(AccessControl.Strip(stored));
    }

    public async Task<OperationResult> SetEmployeePermissionsAsync(
        IReadOnlyCollection<AccessRight> permissions, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        if (await access.DemandAsync(AccessRight.ManageUsers, cancellationToken) is { Succeeded: false } denied)
        {
            return denied;
        }

        var granted = AccessRules.Grantable.Where(permissions.Contains).ToList();
        await settings.UpdateAsync(current => current with { Store = current.Store with { EmployeePermissions = granted } }, cancellationToken);
        return OperationResult.Success;
    }

    public async Task<OperationResult> SetLockAfterMinutesAsync(int minutes, CancellationToken cancellationToken = default)
    {
        if (await access.DemandAsync(AccessRight.ManageUsers, cancellationToken) is { Succeeded: false } denied)
        {
            return denied;
        }

        var limited = Math.Clamp(minutes, 0, StoreSettings.MaxLockAfterMinutes);
        await settings.UpdateAsync(current => current with { Store = current.Store with { LockAfterMinutes = limited } }, cancellationToken);
        return OperationResult.Success;
    }

    private static List<ValidationIssue> Validate(UserAccount user, string password, string confirmation, bool isPasswordRequired)
    {
        var issues = UserAccountValidator.Validate(user).ToList();
        if (isPasswordRequired || password.Length > 0 || confirmation.Length > 0)
        {
            issues.AddRange(UserAccountValidator.ValidatePassword(password, confirmation, user.Login));
        }

        return issues;
    }

    private static string DescribeWait(TimeSpan wait)
    {
        var minutes = (int)Math.Ceiling(wait.TotalMinutes);
        return minutes <= 1 ? "em 1 minuto" : $"em {minutes} minutos";
    }

    /// <summary>Confere a senha e conta os erros seguidos. Devolve o usuário completo, para ser gravado.</summary>
    private async Task<OperationResult<UserAccount>> CheckPasswordAsync(string login, string password, CancellationToken cancellationToken)
    {
        var user = await users.FindByLoginAsync(UserAccount.NormalizeLogin(login), cancellationToken);
        if (user is null)
        {
            PasswordHash.Matches(password ?? string.Empty, DecoyHash.Value);
            return Operation.Failure<UserAccount>(InvalidCode, "Usuário ou senha incorretos.");
        }

        if (GetWait(user) is { } wait)
        {
            return Operation.Failure<UserAccount>("user.signin.locked", wait);
        }

        if (!PasswordHash.Matches(password ?? string.Empty, user.PasswordHash))
        {
            return Operation.Failure<UserAccount>(await FailAsync(user, "Usuário ou senha incorretos.", InvalidCode, cancellationToken));
        }

        if (!user.IsActive)
        {
            return Operation.Failure<UserAccount>("user.signin.inactive", "Este usuário foi desativado. Fale com um administrador da loja.");
        }

        user.FailedAttempts = 0;
        user.LockedUntilUtc = null;
        return Operation.Success(user);
    }

    private string? GetWait(UserAccount user) => user.LockedUntilUtc is { } until && until > Now
        ? $"Muitas tentativas erradas seguidas. Tente de novo {DescribeWait(until - Now)}."
        : null;

    private async Task<IReadOnlyList<ValidationIssue>> FailAsync(UserAccount user, string message, string code, CancellationToken cancellationToken)
    {
        user.FailedAttempts++;
        var lockout = AccessRules.GetLockout(user.FailedAttempts);
        user.LockedUntilUtc = lockout is { } wait ? Now + wait : null;
        await users.RecordAttemptAsync(user, cancellationToken);
        return lockout is { } duration
            ? [ValidationIssue.Error("user.signin.locked", $"{message} Por segurança, espere para tentar de novo: libera {DescribeWait(duration)}.")]
            : [ValidationIssue.Error(code, message)];
    }
}
