using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;

namespace StockManager.UnitTests;

/// <summary>Papéis, senhas, esperas depois de erros e o código de recuperação.</summary>
public sealed class AccessRulesTests
{
    private static UserAccount Create(UserRole role, bool isActive = true) =>
        new() { Name = "Pessoa", Login = "pessoa", Role = role, IsActive = isActive };

    private static IEnumerable<string> CodesOf(UserAccount user) => UserAccountValidator.Validate(user).Select(issue => issue.Code);

    [Fact]
    public void Administrador_pode_tudo_e_funcionario_so_o_que_foi_liberado()
    {
        var everything = Enum.GetValues<AccessRight>();
        Assert.All(everything, right => Assert.True(AccessRules.Allows(Create(UserRole.Administrator), right, [])));
        Assert.All(everything, right => Assert.Equal(
            AccessRules.EmployeeDefaults.Contains(right), AccessRules.Allows(Create(UserRole.Employee), right, AccessRules.EmployeeDefaults)));

        Assert.All(
            everything.Where(right => right.IsAdministratorOnly()),
            right => Assert.False(AccessRules.Allows(Create(UserRole.Employee), right, everything)));
        Assert.False(AccessRules.Allows(Create(UserRole.Administrator, isActive: false), AccessRight.RegisterSales, everything));
        Assert.False(AccessRules.Allows(null, AccessRight.RegisterSales, everything));
        Assert.Equal([AccessRight.ManageSettings, AccessRight.ManageUsers, AccessRight.RestoreData], everything.Where(right => right.IsAdministratorOnly()));
        Assert.DoesNotContain(AccessRules.Grantable, right => right.IsAdministratorOnly());
    }

    [Fact]
    public void Funcionario_comeca_vendendo_sem_ver_custos_nem_cancelar()
    {
        Assert.Equal(
            [AccessRight.StockEntries, AccessRight.RegisterSales, AccessRight.ManageCustomers, AccessRight.MakeBackups, AccessRight.OperateCashRegister],
            AccessRules.EmployeeDefaults);
        Assert.Equal(AccessRules.EmployeeDefaults, new StoreSettings().EmployeePermissions);
        Assert.All(Enum.GetValues<AccessRight>(), right =>
        {
            Assert.False(string.IsNullOrWhiteSpace(right.ToDisplayName()));
            Assert.DoesNotContain(nameof(AccessRight), right.ToDisplayName(), StringComparison.Ordinal);
        });
        Assert.Equal(("Administrador", "Funcionário"), (UserRole.Administrator.ToDisplayName(), UserRole.Employee.ToDisplayName()));
    }

    [Theory]
    [InlineData(1, null)]
    [InlineData(5, null)]
    [InlineData(6, 1)]
    [InlineData(7, 2)]
    [InlineData(8, 4)]
    [InlineData(9, 8)]
    [InlineData(10, 15)]
    [InlineData(40, 15)]
    public void Espera_cresce_depois_das_tentativas_livres(int failures, int? minutes)
    {
        Assert.Equal(minutes is { } value ? TimeSpan.FromMinutes(value) : null, AccessRules.GetLockout(failures));
    }

    [Fact]
    public void Codigo_de_recuperacao_nao_tem_caracteres_que_se_confundem()
    {
        var codes = Enumerable.Range(0, 200).Select(_ => RecoveryCode.Create()).ToList();
        Assert.All(codes, code => Assert.Matches("^[A-HJ-NP-Z2-9]{4}(-[A-HJ-NP-Z2-9]{4}){3}$", code));
        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.Equal("ABCD2345EFGH6789", RecoveryCode.Normalize(" abcd-2345 efgh-6789 "));
        Assert.Equal(string.Empty, RecoveryCode.Normalize(null));
    }

    [Fact]
    public void Senha_e_guardada_so_como_resumo()
    {
        var hash = PasswordHash.Create("segredo");
        Assert.DoesNotContain("segredo", hash, StringComparison.Ordinal);
        Assert.NotEqual(hash, PasswordHash.Create("segredo"));
        Assert.True(PasswordHash.Matches("segredo", hash));
        Assert.False(PasswordHash.Matches("Segredo", hash));
        Assert.False(PasswordHash.Matches("segredo", ""));
        Assert.False(PasswordHash.Matches("segredo", "1.x.y"));
        Assert.False(PasswordHash.Matches("segredo", "abc.def.ghi"));
    }

    [Fact]
    public void Nome_de_usuario_aceita_so_caracteres_simples()
    {
        var user = Create(UserRole.Employee);
        user.Login = "  Ana.Souza_2 ";
        user.Name = "  Ana Souza\t";
        user.Normalize();
        Assert.Equal(("ana.souza_2", "Ana Souza"), (user.Login, user.Name));
        Assert.Empty(CodesOf(user));

        user.Login = "jo";
        Assert.Equal(["user.login.length"], CodesOf(user));
        user.Login = "joão";
        Assert.Equal(["user.login.characters"], CodesOf(user));
        user.Login = "ana souza";
        Assert.Equal(["user.login.characters"], CodesOf(user));
        user.Login = string.Empty;
        user.Name = " ";
        Assert.Equal(["user.name.required", "user.login.required"], CodesOf(user));
    }

    [Theory]
    [InlineData("12345", "12345", "user.password.short")]
    [InlineData("aaaaaa", "aaaaaa", "user.password.repeated")]
    [InlineData("Pessoa", "Pessoa", "user.password.login")]
    [InlineData("loja-123", "loja-124", "user.password.confirmation")]
    [InlineData("loja-123", "loja-123", null)]
    public void Senha_nova_e_conferida(string password, string confirmation, string? code)
    {
        Assert.Equal(code, UserAccountValidator.ValidatePassword(password, confirmation, "pessoa").Select(issue => issue.Code).SingleOrDefault());
    }
}
