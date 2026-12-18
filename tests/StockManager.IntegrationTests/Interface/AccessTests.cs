using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.ViewModels;
using StockManager.Desktop.ViewModels.Dialogs;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Interface;

/// <summary>Entrada com senha, cadastro de usuários e o que cada um vê e pode fazer na interface.</summary>
[Collection(InterfaceGroup.Name)]
public sealed class AccessTests(StoreHost host)
{
    private const string CodePattern = "^[A-HJ-NP-Z2-9]{4}(-[A-HJ-NP-Z2-9]{4}){3}$";

    private static FrameworkElement Behind(RunningStore app) => (FrameworkElement)app.Window.FindName("Behind");

    [Fact]
    public async Task Primeira_abertura_cria_o_administrador_e_as_seguintes_pedem_senha()
    {
        using var folder = new TemporaryFolder();
        await host.RunAsync(folder, async app =>
        {
            await app.WaitForAsync(() => app.Shell.Gate is not null, "mostrar a entrada");
            Assert.Equal(SignInMode.CreateAdministrator, app.Gate.Mode);
            Assert.Equal(Visibility.Hidden, Behind(app).Visibility);
            Assert.False(app.Shell.HandleShortcut(Key.D3, ModifierKeys.Alt));
            app.AssertAccessible();

            (app.Gate.Name, app.Gate.Login, app.Gate.Password, app.Gate.Confirmation) = ("Carla", "carla", "123", "123");
            app.Gate.SubmitCommand.Execute(null);
            await app.WaitForAsync(() => app.Gate.Error.Length > 0, "recusar a senha curta");
            Assert.Contains("6 caracteres", app.Gate.Error, StringComparison.Ordinal);
            Assert.Equal(SignInMode.CreateAdministrator, app.Gate.Mode);

            var code = await app.CreateAdministratorAsync();
            Assert.Matches(CodePattern, code);
            Assert.IsType<HomeViewModel>(app.Shell.CurrentPage);
            Assert.Equal(("Carla", true, true), (app.Shell.UserName, app.Shell.IsAdministrator, app.Shell.CanManageUsers));
            Assert.Equal(Visibility.Visible, Behind(app).Visibility);
            app.AssertAccessible();
        });

        await host.RunAsync(folder, async app =>
        {
            await app.WaitForAsync(() => app.Shell.Gate is not null, "pedir a senha");
            Assert.Equal((SignInMode.SignIn, string.Empty), (app.Gate.Mode, app.Gate.Login));
            Assert.Null(app.Shell.CurrentPage);

            (app.Gate.Login, app.Gate.Password) = ("carla", "errada");
            app.Gate.SubmitCommand.Execute(null);
            await app.WaitForAsync(() => app.Gate.Error.Length > 0, "recusar a senha errada");
            Assert.Equal("Usuário ou senha incorretos.", app.Gate.Error);
            Assert.Empty(app.Gate.Password);

            await app.SignInAsync("carla", RunningStore.AdminPassword);
            Assert.Equal("Carla", app.Shell.UserName);
        });
    }

    [Fact]
    public Task Funcionario_cadastrado_pelo_administrador_pede_autorizacao_para_o_que_nao_pode() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        var belt = await app.AddAsync(SampleStore.Belt, stock: 5);
        await app.Get<ICategoryService>().AddSuggestedAsync();
        await app.Get<ISettingsService>().UpdateAsync(settings => settings with { Store = settings.Store with { UsesCategories = true } });
        Assert.True(await CostColumnShownAsync(app));

        app.Shell.ManageUsersCommand.Execute(null);
        await app.WaitForAsync(() => app.Shell.CurrentPage is UsersViewModel { Items.Count: 1 }, "abrir os usuários");
        var users = (UsersViewModel)app.Shell.CurrentPage!;
        Assert.Equal(AccessRules.Grantable.Count, users.Permissions.Count);
        Assert.Equal(AccessRules.EmployeeDefaults, users.Permissions.Where(option => option.IsGranted).Select(option => option.Right));
        Assert.Equal("Carla (você)", users.Items[0].Name);
        app.AssertAccessible();

        users.AddCommand.Execute(null);
        var dialog = await app.DialogAsync<UserDialogViewModel>();
        app.AssertAccessible();
        (dialog.Name, dialog.Login, dialog.Password, dialog.Confirmation) = ("Davi", "davi", RunningStore.EmployeePassword, "outra");
        dialog.SaveCommand.Execute(null);
        await app.WaitForAsync(() => dialog.Issues.Count > 0, "recusar a confirmação diferente");
        Assert.Equal("user.password.confirmation", dialog.Issues[0].Code);
        (dialog.Password, dialog.Confirmation) = (RunningStore.EmployeePassword, RunningStore.EmployeePassword);
        dialog.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.WaitForAsync(() => users.Items.Count == 2, "mostrar o funcionário");
        Assert.Equal(("Davi", "Funcionário", "Ativo"), (users.Items[1].Name, users.Items[1].Role, users.Items[1].Status));

        app.Shell.SignOutCommand.Execute(null);
        await app.SignInAsync("davi", RunningStore.EmployeePassword);
        Assert.Equal(("Davi", false, false), (app.Shell.UserName, app.Shell.IsAdministrator, app.Shell.CanManageUsers));
        Assert.IsType<HomeViewModel>(app.Shell.CurrentPage);
        app.Shell.NavigateCommand.Execute(StorePage.Users);
        await app.NotificationAsync("não tem acesso a esta tela");
        Assert.IsType<HomeViewModel>(app.Shell.CurrentPage);
        Assert.False(await CostColumnShownAsync(app));
        await app.GoToAsync(StorePage.Products);
        var products = Assert.IsType<ProductsViewModel>(app.Shell.CurrentPage);

        await app.WaitForAsync(() => products.Items.Count == 1, "listar o cinto");
        products.SetSelection(products.Items.ToList());
        products.EditCommand.Execute(null);
        var authorization = await app.DialogAsync<AuthorizationDialogViewModel>();
        Assert.StartsWith("Davi não tem permissão para alterar produtos.", authorization.Message, StringComparison.Ordinal);
        app.AssertAccessible();
        (authorization.Login, authorization.Password) = ("davi", RunningStore.EmployeePassword);
        authorization.ConfirmCommand.Execute(null);
        await app.WaitForAsync(() => authorization.Error.Length > 0, "recusar quem também não pode");
        Assert.Contains("também não tem permissão", authorization.Error, StringComparison.Ordinal);
        (authorization.Login, authorization.Password) = ("carla", RunningStore.AdminPassword);
        authorization.ConfirmCommand.Execute(null);
        var editor = await app.DialogAsync<ProductEditorViewModel>();
        Assert.True(editor.ShowsCosts);
        editor.Price = 150;
        editor.SaveCommand.Execute(null);
        await app.DialogsClosedAsync();
        Assert.Equal(150, (await app.Get<ICatalogService>().FindAsync(belt.Id))!.Price);
        Assert.False(app.Shell.Access.Has(AccessRight.EditProducts));

        products.EnterStockCommand.Execute(null);
        (await app.DialogAsync<StockEntryDialogViewModel>()).CancelCommand.Execute(null);
        await app.DialogsClosedAsync();
        products.AdjustStockCommand.Execute(null);
        (await app.DialogAsync<AuthorizationDialogViewModel>()).CancelCommand.Execute(null);
        await app.DialogsClosedAsync();

        await app.Get<ISettingsService>().UpdateAsync(settings => settings with
        {
            Store = settings.Store with { EmployeePermissions = [.. AccessRules.EmployeeDefaults, AccessRight.EditProducts] },
        });
        products.EditCommand.Execute(null);
        editor = await app.DialogAsync<ProductEditorViewModel>();
        Assert.False(editor.ShowsCosts);
        Assert.DoesNotContain(app.Find<TextBlock>(), text => text.Text == "Lucro estimado");
        app.AssertAccessible();
        editor.CancelCommand.Execute(null);
        await app.DialogsClosedAsync();
    });

    /// <summary>Abre as categorias e diz se a coluna do valor a custo aparece.</summary>
    private static async Task<bool> CostColumnShownAsync(RunningStore app)
    {
        await app.GoToAsync(StorePage.Categories);
        var categories = Assert.IsType<CategoriesViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => categories.Items.Count > 0, "listar as categorias");
        var headers = app.Find<DataGridColumnHeader>().Select(header => header.Content as string).ToList();
        Assert.Contains("Valor de venda", headers);
        return headers.Contains("Valor a custo");
    }

    [Fact]
    public Task Janela_parada_bloqueia_e_outra_pessoa_nao_continua_o_que_estava_aberto() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        await app.AddAsync(SampleStore.Belt, stock: 5);
        await app.GoToAsync(StorePage.Products);
        var products = Assert.IsType<ProductsViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => products.Items.Count == 1, "listar o cinto");
        products.SetSelection(products.Items.ToList());

        products.EnterStockCommand.Execute(null);
        var entry = await app.DialogAsync<StockEntryDialogViewModel>();
        app.Shell.LockCommand.Execute(null);
        await app.WaitForAsync(() => app.Shell.Gate is not null, "bloquear a janela");
        Assert.Equal(("carla", Visibility.Hidden), (app.Gate.Login, Behind(app).Visibility));
        await app.SignInAsync("carla", RunningStore.AdminPassword);
        Assert.Same(entry, Assert.Single(app.Shell.Dialogs.Open));

        app.Clock.Now = app.Clock.Now.AddMinutes(StoreSettings.DefaultLockAfterMinutes - 1);
        app.Shell.CheckIdle();
        await app.IdleAsync();
        Assert.Null(app.Shell.Gate);
        app.Clock.Now = app.Clock.Now.AddMinutes(1);
        app.Shell.CheckIdle();
        await app.WaitForAsync(() => app.Shell.Gate is not null, "bloquear a janela parada");
        Assert.Contains($"{StoreSettings.DefaultLockAfterMinutes} minutos sem uso", app.Gate.Notice, StringComparison.Ordinal);
        app.AssertAccessible();

        // Outra pessoa entra: o que estava aberto é fechado sem salvar.
        var users = app.Get<IUserService>();
        await app.WaitForAsync(() => !app.Gate.SubmitCommand.IsRunning, "esperar a entrada");
        Assert.True((await users.SaveAsync(new() { Name = "Rita", Login = "rita", Role = UserRole.Administrator }, "rita-2026", "rita-2026")).Succeeded);
        await app.SignInAsync("rita", "rita-2026");
        await app.DialogsClosedAsync();
        Assert.Equal("Rita", app.Shell.UserName);
    });

    [Fact]
    public Task Administrador_recupera_a_senha_e_troca_o_codigo() => host.RunAsync(async app =>
    {
        var code = await app.CreateAdministratorAsync();
        app.Shell.SignOutCommand.Execute(null);
        await app.WaitForAsync(() => app.Shell.Gate is not null, "voltar para a entrada");
        app.Gate.RecoverCommand.Execute(null);
        await app.IdleAsync();
        Assert.Equal(SignInMode.Recover, app.Gate.Mode);
        app.AssertAccessible();

        (app.Gate.Login, app.Gate.Code, app.Gate.Password, app.Gate.Confirmation) = ("carla", code.ToLowerInvariant(), "senha-nova", "senha-nova");
        app.Gate.SubmitCommand.Execute(null);
        await app.WaitForAsync(() => app.Gate.Mode == SignInMode.ShowCode, "mostrar o código novo");
        Assert.Matches(CodePattern, app.Gate.NewCode);
        Assert.NotEqual(code, app.Gate.NewCode);
        app.Gate.SubmitCommand.Execute(null);
        await app.ReadyAsync();
        Assert.Equal("Carla", app.Shell.UserName);

        app.Shell.ChangePasswordCommand.Execute(null);
        var change = await app.DialogAsync<ChangePasswordDialogViewModel>();
        app.AssertAccessible();
        (change.Current, change.Password, change.Confirmation) = ("senha-nova", "mais-nova", "mais-nova");
        change.ConfirmCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.NotificationAsync("Senha trocada");

        app.Shell.CreateRecoveryCodeCommand.Execute(null);
        await app.AnswerAsync(confirm: true);
        var shown = await app.DialogAsync<RecoveryCodeDialogViewModel>();
        Assert.Matches(CodePattern, shown.Code);
        app.AssertAccessible();
        shown.DoneCommand.Execute(null);
        await app.DialogsClosedAsync();
    });
}
