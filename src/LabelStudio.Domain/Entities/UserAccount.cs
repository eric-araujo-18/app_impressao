using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace LabelStudio.Domain.Entities;

/// <summary>
/// Pessoa que entra no StockManager. Usuários nunca são apagados, só desativados, para que o nome deles continue explicando o
/// histórico. As senhas são guardadas apenas como resumo.
/// </summary>
public sealed class UserAccount
{
    public const int NameMaxLength = 80;
    public const int LoginMinLength = 3;
    public const int LoginMaxLength = 40;
    public const int PasswordMinLength = 6;
    public const int PasswordMaxLength = 128;
    public const int HashMaxLength = 200;

    public int Id { get; set; }

    public Guid PublicId { get; set; } = Guid.NewGuid();

    /// <summary>Nome que aparece nas vendas e nas movimentações.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Nome de usuário, sempre em minúsculas.</summary>
    public string Login { get; set; } = string.Empty;

    public UserRole Role { get; set; } = UserRole.Employee;

    public string PasswordHash { get; set; } = string.Empty;

    /// <summary>Resumo do código que permite a um administrador trocar a senha esquecida; vazio para funcionários.</summary>
    public string RecoveryHash { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    /// <summary>Tentativas erradas seguidas; zera ao acertar a senha.</summary>
    public int FailedAttempts { get; set; }

    /// <summary>Até quando novas tentativas são recusadas, depois de muitos erros seguidos.</summary>
    public DateTime? LockedUntilUtc { get; set; }

    public DateTime? LastSignInAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public bool IsAdministrator => Role == UserRole.Administrator;

    /// <summary>Converte o nome de usuário para a forma gravada: sem espaços nas pontas e em minúsculas.</summary>
    public static string NormalizeLogin(string? login) => (login ?? string.Empty).Trim().ToLowerInvariant();

    public void Normalize()
    {
        Name = TextCleaner.Line(Name);
        Login = NormalizeLogin(Login);
    }

    public UserAccount Clone() => (UserAccount)MemberwiseClone();

    /// <summary>Texto que os leitores de tela anunciam quando o usuário aparece em uma lista.</summary>
    public override string ToString() => Name;
}
