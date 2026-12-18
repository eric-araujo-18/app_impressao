using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Infrastructure.Storage;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Persistence;

/// <summary>Usuários, entrada com senha e o que cada um pode fazer, gravados no banco compartilhado.</summary>
public sealed class UserTests : StoreTest
{
    private static string? CodeOf(OperationResult result) => result.Issues.Select(issue => issue.Code).FirstOrDefault();

    [Fact]
    public async Task Sem_usuarios_nada_e_controlado_e_o_primeiro_vira_administrador()
    {
        Assert.False(await Users.HasAccountsAsync(Token));
        var product = await AddProductAsync("Boné", 50);
        Assert.True((await Stock.AdjustAsync(product.Id, 3, "Contagem", cancellationToken: Token)).Succeeded);

        var weak = await Users.CreateAdministratorAsync(new NewAccount("Carla", "carla", "123", "123"), Token);
        Assert.Equal("user.password.short", CodeOf(weak));
        Assert.Equal("user.password.login", CodeOf(await Users.CreateAdministratorAsync(new NewAccount("Carla", "carlas", "CarlaS", "CarlaS"), Token)));
        Assert.Equal("user.login.characters", CodeOf(await Users.CreateAdministratorAsync(
            new NewAccount("Carla", "carla souza", AdminPassword, AdminPassword), Token)));
        Assert.False(await Users.HasAccountsAsync(Token));

        var created = await Users.CreateAdministratorAsync(new NewAccount(" Carla ", " Carla ", AdminPassword, AdminPassword), Token);
        Assert.True(created.Succeeded, created.ErrorMessage);
        Assert.Matches("^[A-HJ-NP-Z2-9]{4}(-[A-HJ-NP-Z2-9]{4}){3}$", created.Value);
        Assert.Equal(("Carla", "carla", UserRole.Administrator), (Access.User!.Name, Access.User.Login, Access.User.Role));
        Assert.Equal((string.Empty, string.Empty), (Access.User.PasswordHash, Access.User.RecoveryHash));
        Assert.True(Access.IsEnforced);

        var second = await Users.CreateAdministratorAsync(new NewAccount("Outra", "outra", AdminPassword, AdminPassword), Token);
        Assert.Equal("user.first.exists", CodeOf(second));

        var stored = (await App.Get<IUserRepository>().FindByLoginAsync("carla", Token))!;
        Assert.DoesNotContain(AdminPassword, stored.PasswordHash, StringComparison.Ordinal);
        Assert.True(PasswordHash.Matches(AdminPassword, stored.PasswordHash));
        Assert.True(PasswordHash.Matches(RecoveryCode.Normalize(created.Value), stored.RecoveryHash));
    }

    [Fact]
    public async Task Entrada_confere_a_senha_e_faz_esperar_depois_de_muitos_erros()
    {
        await CreateAccountsAsync();
        Users.SignOut();
        Assert.Null(Access.User);

        var unknown = await Users.SignInAsync("ninguem", EmployeePassword, Token);
        var wrong = await Users.SignInAsync("davi", "senha-errada", Token);
        Assert.Equal(unknown.ErrorMessage, wrong.ErrorMessage);
        Assert.Equal("Usuário ou senha incorretos.", wrong.ErrorMessage);

        for (var attempt = 2; attempt <= AccessRules.FreeAttempts; attempt++)
        {
            Assert.Equal("user.signin.invalid", CodeOf(await Users.SignInAsync("DAVI", "senha-errada", Token)));
        }

        var locked = await Users.SignInAsync("davi", "senha-errada", Token);
        Assert.Equal("user.signin.locked", CodeOf(locked));
        Assert.Contains("em 1 minuto", locked.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal("user.signin.locked", CodeOf(await Users.SignInAsync("davi", EmployeePassword, Token)));
        Assert.Null(Access.User);

        Clock.Now = Clock.Now.AddMinutes(1);
        var signedIn = await Users.SignInAsync(" Davi ", EmployeePassword, Token);
        Assert.True(signedIn.Succeeded, signedIn.ErrorMessage);
        Assert.Equal("Davi", Access.User!.Name);
        var stored = (await App.Get<IUserRepository>().FindByLoginAsync("davi", Token))!;
        Assert.Equal((0, null, Clock.Now.UtcDateTime), (stored.FailedAttempts, stored.LockedUntilUtc, stored.LastSignInAtUtc));
    }

    [Fact]
    public async Task Funcionario_so_faz_o_que_a_loja_liberou()
    {
        var product = await AddProductAsync("Boné", 50);
        var (admin, employee) = await CreateAccountsAsync();
        Assert.Equal(UserRole.Employee, employee.Role);

        Assert.True((await Stock.RegisterAsync(new StockEntry(product.Id, StockMovementKind.Purchase, 5, "Compra"), Token)).Succeeded);
        Assert.Equal("Davi", (await GetMovementsAsync(product))[^1].RegisteredBy);
        Assert.Equal(AccessControl.DeniedCode, CodeOf(await Stock.AdjustAsync(product.Id, 3, "Contagem", cancellationToken: Token)));
        Assert.Equal(AccessControl.DeniedCode, CodeOf(await Stock.RegisterAsync(new StockEntry(product.Id, StockMovementKind.Loss, 1, "Quebra"), Token)));
        var family = (await Catalog.FindAsync(product.FamilyId, Token))!;
        family.Price = 1;
        var denied = await Catalog.SaveAsync(family, cancellationToken: Token);
        Assert.Equal(AccessControl.DeniedCode, CodeOf(denied));
        Assert.Contains("Cadastrar e alterar produtos", denied.ErrorMessage, StringComparison.Ordinal);
        await Assert.ThrowsAsync<AccessDeniedException>(() => Catalog.DeleteAsync([family.Id], Token));
        await Assert.ThrowsAsync<AccessDeniedException>(() => Users.GetAllAsync(Token));
        Assert.Equal(AccessControl.DeniedCode, CodeOf(await Users.SetEmployeePermissionsAsync([AccessRight.EditProducts], Token)));
        Assert.Equal(50, (await Catalog.FindAsync(product.FamilyId, Token))!.Price);

        var refused = await Users.VerifyAsync("davi", EmployeePassword, AccessRight.EditProducts, Token);
        Assert.Equal("user.authorize.permission", CodeOf(refused));
        var authorizer = await Users.VerifyAsync("carla", AdminPassword, AccessRight.EditProducts, Token);
        Assert.True(authorizer.Succeeded, authorizer.ErrorMessage);
        Assert.Equal("Davi", Access.User!.Name);
        using (Access.Authorize(authorizer.Value!))
        {
            Assert.True((await Catalog.SaveAsync(family, cancellationToken: Token)).Succeeded);
            Assert.True((await Stock.AdjustAsync(product.Id, 3, "Contagem", cancellationToken: Token)).Succeeded);
        }

        Assert.Equal("Davi, autorizado por Carla", (await GetMovementsAsync(product))[^1].RegisteredBy);
        Assert.Equal(AccessControl.DeniedCode, CodeOf(await Stock.AdjustAsync(product.Id, 2, "Contagem", cancellationToken: Token)));

        Assert.True((await Users.SignInAsync("carla", AdminPassword, Token)).Succeeded);
        Assert.True((await Users.SetEmployeePermissionsAsync([AccessRight.StockAdjustments, AccessRight.ManageUsers], Token)).Succeeded);
        Assert.Equal([AccessRight.StockAdjustments], App.Get<ISettingsService>().Current.Store.EmployeePermissions);
        Assert.Equal(2, (await Users.GetAllAsync(Token)).Count);
        Assert.All(await Users.GetAllAsync(Token), user => Assert.Empty(user.PasswordHash));
        Assert.Equal(admin.Name, Access.User!.Name);

        Assert.True((await Users.SignInAsync("davi", EmployeePassword, Token)).Succeeded);
        Assert.True((await Stock.AdjustAsync(product.Id, 2, "Contagem", cancellationToken: Token)).Succeeded);
        Assert.Equal(AccessControl.DeniedCode, CodeOf(await Stock.RegisterAsync(new StockEntry(product.Id, StockMovementKind.Purchase, 1, "Compra"), Token)));
    }

    [Fact]
    public async Task Sempre_sobra_um_administrador_ativo()
    {
        var (admin, employee) = await CreateAccountsAsync();
        Assert.True((await Users.SignInAsync("carla", AdminPassword, Token)).Succeeded);

        var self = Access.User!.Clone();
        self.IsActive = false;
        Assert.Equal("user.self", CodeOf(await Users.SaveAsync(self, cancellationToken: Token)));
        self.IsActive = true;
        self.Role = UserRole.Employee;
        Assert.Equal("user.self", CodeOf(await Users.SaveAsync(self, cancellationToken: Token)));

        var stored = (await App.Get<IUserRepository>().FindAsync(admin.Id, Token))!;
        stored.Role = UserRole.Employee;
        Assert.Equal("user.admin.last", CodeOf(OperationResult.Failure(await App.Get<IUserRepository>().SaveAsync(stored, Token))));
        Assert.True((await App.Get<IUserRepository>().FindAsync(admin.Id, Token))!.IsAdministrator);

        var renamed = employee.Clone();
        renamed.Login = "CARLA";
        Assert.Equal("user.login.duplicate", CodeOf(await Users.SaveAsync(renamed, cancellationToken: Token)));

        var promoted = employee.Clone();
        promoted.Role = UserRole.Administrator;
        Assert.True((await Users.SaveAsync(promoted, cancellationToken: Token)).Succeeded);
        self.Role = UserRole.Administrator;
        self.IsActive = true;
        self.Name = "Carla Souza";
        Assert.True((await Users.SaveAsync(self, cancellationToken: Token)).Succeeded);
        Assert.Equal("Carla Souza", Access.User!.Name);
    }

    [Fact]
    public async Task Usuario_desativado_nao_entra_e_sai_se_ja_estava_dentro()
    {
        var (_, employee) = await CreateAccountsAsync();
        var companion = await OpenCompanionAsync(SingleInstance.StockManager);
        using (companion)
        {
            var other = companion.Get<IUserService>();
            Assert.True((await other.SignInAsync("carla", AdminPassword, Token)).Succeeded);
            var inactive = employee.Clone();
            inactive.IsActive = false;
            Assert.True((await other.SaveAsync(inactive, cancellationToken: Token)).Succeeded);
        }

        Assert.Equal("Davi", Access.User!.Name);
        Assert.False(await Access.RefreshAsync(Token));
        Assert.Null(Access.User);
        Assert.Equal("user.signin.inactive", CodeOf(await Users.SignInAsync("davi", EmployeePassword, Token)));
        Assert.Equal("user.signin.invalid", CodeOf(await Users.SignInAsync("davi", "outra-senha", Token)));
    }

    [Fact]
    public async Task Codigo_de_recuperacao_troca_a_senha_esquecida_uma_vez()
    {
        var created = await Users.CreateAdministratorAsync(new NewAccount("Carla", "carla", AdminPassword, AdminPassword), Token);
        Users.SignOut();

        Assert.Equal("user.recovery.invalid", CodeOf(await Users.RecoverAsync("carla", "AAAA-BBBB-CCCC-DDDD", "nova-senha", "nova-senha", Token)));
        Assert.Equal("user.recovery.invalid", CodeOf(await Users.RecoverAsync("ninguem", created.Value!, "nova-senha", "nova-senha", Token)));
        Assert.Equal("user.password.confirmation", CodeOf(await Users.RecoverAsync("carla", created.Value!, "nova-senha", "outra", Token)));

        var typed = created.Value!.Replace("-", " ", StringComparison.Ordinal).ToLowerInvariant();
        var recovered = await Users.RecoverAsync("carla", typed, "nova-senha", "nova-senha", Token);
        Assert.True(recovered.Succeeded, recovered.ErrorMessage);
        Assert.NotEqual(created.Value, recovered.Value);
        Assert.Equal("Carla", Access.User!.Name);

        Users.SignOut();
        Assert.Equal("user.signin.invalid", CodeOf(await Users.SignInAsync("carla", AdminPassword, Token)));
        Assert.True((await Users.SignInAsync("carla", "nova-senha", Token)).Succeeded);
        Assert.Equal("user.recovery.invalid", CodeOf(await Users.RecoverAsync("carla", created.Value!, "outra-senha", "outra-senha", Token)));

        Assert.Equal("user.password.current", CodeOf(await Users.ChangePasswordAsync("errada", "mais-nova", "mais-nova", Token)));
        Assert.True((await Users.ChangePasswordAsync("nova-senha", "mais-nova", "mais-nova", Token)).Succeeded);
        var code = await Users.CreateRecoveryCodeAsync(Token);
        Assert.True(code.Succeeded);
        Assert.Equal("user.recovery.invalid", CodeOf(await Users.RecoverAsync("carla", recovered.Value!, "outra-senha", "outra-senha", Token)));
        Assert.True((await Users.RecoverAsync("carla", code.Value!, "outra-senha", "outra-senha", Token)).Succeeded);
    }

    [Fact]
    public async Task Funcionario_nao_tem_codigo_de_recuperacao()
    {
        await CreateAccountsAsync();
        Assert.Equal("user.recovery.admin", CodeOf(await Users.CreateRecoveryCodeAsync(Token)));
        Users.SignOut();
        Assert.Equal("user.recovery.invalid", CodeOf(await Users.RecoverAsync("davi", "AAAA-BBBB-CCCC-DDDD", "nova-senha", "nova-senha", Token)));
    }

    [Fact]
    public async Task LabelStudio_imprime_sem_senha_mas_edita_produtos_so_com_autorizacao()
    {
        var product = await AddProductAsync("Boné", 50);
        var (admin, _) = await CreateAccountsAsync();
        using var labels = await OpenCompanionAsync();
        var products = labels.Get<IProductService>();
        var access = labels.Get<AccessControl>();

        var found = (await products.SearchAsync("Boné", Token)).Single();
        Assert.Equal(product.Id, found.Id);
        Assert.Null(access.User);
        found.Price = 10;
        Assert.Equal(AccessControl.DeniedCode, CodeOf(await products.SaveAsync(found, Token)));
        Assert.Equal(AccessControl.DeniedCode, CodeOf(await products.DuplicateAsync(found.Id, Token)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => products.DeleteAsync([found.Id], Token));

        using (access.Authorize(admin))
        {
            Assert.True((await products.SaveAsync(found, Token)).Succeeded);
        }

        Assert.Equal(10, (await Catalog.FindAsync(product.FamilyId, Token))!.Price);
    }
}
