using System.Security.Cryptography;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Domain.Services;

/// <summary>Quem pode fazer o quê, e o que acontece depois de muitas senhas erradas.</summary>
public static class AccessRules
{
    /// <summary>Erros seguidos aceitos antes de o usuário precisar esperar.</summary>
    public const int FreeAttempts = 5;

    /// <summary>Maior espera depois de erros seguidos.</summary>
    public static readonly TimeSpan MaxLockout = TimeSpan.FromMinutes(15);

    /// <summary>Permissões que podem ser liberadas para funcionários, na ordem em que aparecem na tela.</summary>
    public static IReadOnlyList<AccessRight> Grantable { get; } =
        [.. Enum.GetValues<AccessRight>().Where(permission => !permission.IsAdministratorOnly())];

    /// <summary>
    /// O que um funcionário faz sem precisar de autorização, até a loja mudar: vender, operar o caixa, cadastrar clientes, receber
    /// mercadoria e fazer cópias de segurança. Preços, custos, cancelamentos, ajustes, relatórios e exclusões ficam com os administradores.
    /// </summary>
    public static IReadOnlyList<AccessRight> EmployeeDefaults { get; } =
        [AccessRight.StockEntries, AccessRight.RegisterSales, AccessRight.ManageCustomers, AccessRight.MakeBackups, AccessRight.OperateCashRegister];

    /// <summary>Diz se o usuário pode fazer a ação.</summary>
    /// <param name="user">Usuário; nulo quando ninguém entrou.</param>
    /// <param name="permission">Ação.</param>
    /// <param name="employeePermissions">O que a loja liberou para os funcionários.</param>
    public static bool Allows(UserAccount? user, AccessRight permission, IReadOnlyCollection<AccessRight> employeePermissions)
    {
        ArgumentNullException.ThrowIfNull(employeePermissions);
        return user is { IsActive: true }
            && (user.IsAdministrator || (!permission.IsAdministratorOnly() && employeePermissions.Contains(permission)));
    }

    /// <summary>Espera depois de um erro: nenhuma nas primeiras tentativas, e depois 1, 2, 4, 8 e no máximo 15 minutos.</summary>
    public static TimeSpan? GetLockout(int failedAttempts)
    {
        if (failedAttempts <= FreeAttempts)
        {
            return null;
        }

        var minutes = Math.Pow(2, Math.Min(failedAttempts - FreeAttempts - 1, 4));
        return TimeSpan.FromMinutes(Math.Min(minutes, MaxLockout.TotalMinutes));
    }
}

/// <summary>
/// Código de recuperação do administrador: 16 letras e números, sem os que se confundem (0 e O, 1 e I), em quatro grupos. É mostrado
/// uma única vez, para ser anotado em papel.
/// </summary>
public static class RecoveryCode
{
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int Length = 16;
    private const int GroupLength = 4;

    public static string Create()
    {
        var characters = RandomNumberGenerator.GetItems<char>(Alphabet, Length);
        return string.Join('-', Enumerable.Range(0, Length / GroupLength).Select(group => new string(characters, group * GroupLength, GroupLength)));
    }

    /// <summary>Aceita o código digitado com ou sem hífens e espaços, em maiúsculas ou minúsculas.</summary>
    public static string Normalize(string? code) =>
        new([.. (code ?? string.Empty).ToUpperInvariant().Where(character => !char.IsWhiteSpace(character) && character != '-')]);
}
