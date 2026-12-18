using LabelStudio.Domain.Entities;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Validators;

/// <summary>Regras de um usuário. Nome de usuário repetido e a existência de um administrador ativo são conferidos ao gravar.</summary>
public static class UserAccountValidator
{
    public static IReadOnlyList<ValidationIssue> Validate(UserAccount user)
    {
        ArgumentNullException.ThrowIfNull(user);
        var issues = new List<ValidationIssue>();
        FieldRules.Required(issues, "user.name.required", user.Name, "Informe o nome da pessoa.");
        FieldRules.MaxLength(issues, "user.name.length", "O nome", user.Name, UserAccount.NameMaxLength);
        if (user.Login.Length == 0)
        {
            issues.Add(ValidationIssue.Error("user.login.required", "Informe o nome de usuário, usado para entrar."));
        }
        else if (user.Login.Length is < UserAccount.LoginMinLength or > UserAccount.LoginMaxLength)
        {
            issues.Add(ValidationIssue.Error(
                "user.login.length",
                $"O nome de usuário precisa ter de {UserAccount.LoginMinLength} a {UserAccount.LoginMaxLength} caracteres."));
        }
        else if (!user.Login.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-'))
        {
            issues.Add(ValidationIssue.Error(
                "user.login.characters", "Use no nome de usuário só letras sem acento, números, ponto, hífen ou sublinhado, sem espaços."));
        }

        return issues;
    }

    /// <summary>Confere uma senha nova antes de guardar o resumo dela.</summary>
    /// <param name="password">Senha digitada.</param>
    /// <param name="confirmation">A mesma senha, digitada de novo.</param>
    /// <param name="login">Nome de usuário, que não pode ser usado como senha.</param>
    public static IReadOnlyList<ValidationIssue> ValidatePassword(string password, string confirmation, string login)
    {
        ArgumentNullException.ThrowIfNull(password);
        var issues = new List<ValidationIssue>();
        if (password.Length < UserAccount.PasswordMinLength)
        {
            issues.Add(ValidationIssue.Error("user.password.short", $"A senha precisa ter pelo menos {UserAccount.PasswordMinLength} caracteres."));
        }
        else if (password.Length > UserAccount.PasswordMaxLength)
        {
            issues.Add(ValidationIssue.Error("user.password.long", $"A senha pode ter no máximo {UserAccount.PasswordMaxLength} caracteres."));
        }
        else if (string.Equals(password, login, StringComparison.OrdinalIgnoreCase))
        {
            issues.Add(ValidationIssue.Error("user.password.login", "A senha não pode ser igual ao nome de usuário."));
        }
        else if (password.Distinct().Count() == 1)
        {
            issues.Add(ValidationIssue.Error("user.password.repeated", "A senha não pode ser um mesmo caractere repetido."));
        }
        else if (password != confirmation)
        {
            issues.Add(ValidationIssue.Error("user.password.confirmation", "A confirmação não é igual à senha."));
        }

        return issues;
    }
}
