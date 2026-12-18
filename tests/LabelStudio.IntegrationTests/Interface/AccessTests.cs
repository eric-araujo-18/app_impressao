using LabelStudio.Application.Services;
using LabelStudio.Desktop.ViewModels;
using LabelStudio.Desktop.ViewModels.Dialogs;
using LabelStudio.Domain.Enums;
using LabelStudio.IntegrationTests.Support;

namespace LabelStudio.IntegrationTests.Interface;

/// <summary>Depois que o StockManager cadastra usuários, o LabelStudio continua abrindo sem senha, mas pede autorização para mudar dados.</summary>
[Collection(InterfaceGroup.Name)]
public sealed class AccessTests(InterfaceHost host)
{
    private const string Password = "balcao-2026";

    [Fact]
    public Task Imprime_sem_senha_mas_pede_autorizacao_para_mudar_produtos_e_dados() => host.RunAsync(async app =>
    {
        var users = app.Get<IUserService>();
        Assert.True((await users.CreateAdministratorAsync(new NewAccount("Carla", "carla", Password, Password))).Succeeded);
        users.SignOut();
        await app.IdleAsync();
        Assert.Null(app.Shell.Gate);
        Assert.False(app.Shell.HasUser);

        await app.GoToAsync(AppPage.Products);
        var products = Assert.IsType<ProductsViewModel>(app.Shell.CurrentPage);
        products.AddCommand.Execute(null);
        var authorization = await app.DialogAsync<AuthorizationDialogViewModel>();
        Assert.StartsWith("É preciso autorização para cadastrar produtos.", authorization.Message, StringComparison.Ordinal);
        app.AssertAccessible();
        authorization.CancelCommand.Execute(null);
        await app.DialogsClosedAsync();

        products.AddCommand.Execute(null);
        authorization = await app.DialogAsync<AuthorizationDialogViewModel>();
        (authorization.Login, authorization.Password) = ("carla", "errada");
        authorization.ConfirmCommand.Execute(null);
        await app.WaitForAsync(() => authorization.Error.Length > 0, "recusar a senha errada");
        (authorization.Login, authorization.Password) = ("carla", Password);
        authorization.ConfirmCommand.Execute(null);
        (await app.DialogAsync<ProductDialogViewModel>()).CancelCommand.Execute(null);
        await app.DialogsClosedAsync();
        Assert.False(app.Shell.Access.Has(AccessRight.EditProducts));

        await app.GoToAsync(AppPage.Settings);
        var settings = Assert.IsType<SettingsViewModel>(app.Shell.CurrentPage);
        Assert.True(settings.IsStoreNameLocked);
        settings.RestoreCommand.Execute(null);
        (await app.DialogAsync<AuthorizationDialogViewModel>()).CancelCommand.Execute(null);
        await app.DialogsClosedAsync();
        settings.ChangeFolderCommand.Execute(null);
        (await app.DialogAsync<AuthorizationDialogViewModel>()).CancelCommand.Execute(null);
        await app.DialogsClosedAsync();
        app.AssertAccessible();
    });
}
