using System.Windows.Media;
using System.Windows.Media.Imaging;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Enums;
using StockManager.Desktop.ViewModels;
using StockManager.Desktop.ViewModels.Dialogs;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Interface;

/// <summary>Configurações da loja: só administradores, e as regras gravadas valem nas vendas.</summary>
[Collection(InterfaceGroup.Name)]
public sealed class SettingsTests(StoreHost host)
{
    [Fact]
    public Task Administrador_configura_a_loja_e_a_venda_segue_as_regras() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        await app.GoToAsync(StorePage.Settings);
        var page = Assert.IsType<SettingsViewModel>(app.Shell.CurrentPage);
        Assert.False(page.SaveCommand.CanExecute(null));
        app.AssertAccessible();

        // Os erros aparecem todos juntos e nada é gravado até serem corrigidos.
        (page.StoreName, page.Document, page.WhatsApp) = ("Moda Bela", "11.222.333/0001-82", "85 99876-5432");
        page.MaxDiscountPercent = 5;
        page.PaymentMethods.Single(option => option.Method == PaymentMethod.BankSlip).IsAccepted = false;
        Assert.True(page.HasChanges);
        page.SaveCommand.Execute(null);
        await app.WaitForAsync(() => page.Issues.Count > 0, "recusar o CNPJ");
        Assert.Equal("store.document.cnpj", Assert.Single(page.Issues).Code);
        Assert.Equal(StoreSettings.DefaultMaxDiscountPercent, app.Get<ISettingsService>().Current.Store.MaxDiscountPercent);
        app.AssertAccessible();

        page.Document = "11222333000181";
        page.SaveCommand.Execute(null);
        await app.NotificationAsync("Configurações gravadas.");
        Assert.False(page.HasChanges);
        Assert.Empty(page.Issues);
        Assert.Equal(("11.222.333/0001-81", "(85) 99876-5432"), (page.Document, page.WhatsApp));
        var settings = app.Get<ISettingsService>().Current;
        Assert.Equal(("Moda Bela", 5m), (settings.DefaultStoreName, settings.Store.MaxDiscountPercent));
        Assert.DoesNotContain(PaymentMethod.BankSlip, settings.Store.PaymentMethods);

        // Desfazer volta ao que está gravado.
        page.StoreName = "Outro nome";
        page.DiscardCommand.Execute(null);
        Assert.Equal(("Moda Bela", false), (page.StoreName, page.HasChanges));

        // Logotipo e tema valem na hora.
        app.Desk.NextPath = CreateImage(Path.Combine(app.Location.DataDirectory, "logotipo.png"));
        page.ChooseLogoCommand.Execute(null);
        await app.NotificationAsync("Logotipo gravado.");
        Assert.NotNull(page.Logo);
        Assert.NotNull(app.Get<ISettingsService>().Current.Store.LogoId);
        app.AssertAccessible();
        page.RemoveLogoCommand.Execute(null);
        await app.AnswerAsync(true);
        await app.NotificationAsync("Logotipo retirado.");
        Assert.Null(page.Logo);
        Assert.Null(app.Get<ISettingsService>().Current.Store.LogoId);

        page.Theme = AppTheme.Dark;
        await app.WaitForAsync(() => app.Get<ISettingsService>().Current.Theme == AppTheme.Dark, "gravar o tema");

        // Mudar a pasta pede confirmação; sem ela, nada é copiado.
        var folder = Path.Combine(app.Location.DataDirectory, "Outra pasta");
        app.Desk.NextPath = folder;
        page.ChangeFolderCommand.Execute(null);
        await app.AnswerAsync(false);
        Assert.False(app.Location.ContainsData(folder));

        // A venda nova já segue as regras gravadas.
        var belt = await app.AddAsync(SampleStore.Belt, stock: 1);
        await app.GoToAsync(StorePage.Checkout);
        var checkout = Assert.IsType<CheckoutViewModel>(app.Shell.CurrentPage);
        checkout.Finder.Query = (await app.Get<ICatalogService>().FindAsync(belt.Id))!.Variations[0].Code;
        Assert.True(await checkout.AddTypedAsync());
        checkout.FinishCommand.Execute(null);
        var finish = await app.DialogAsync<FinishSaleDialogViewModel>();
        Assert.DoesNotContain(finish.Methods, choice => choice.Value == PaymentMethod.BankSlip);
        Assert.Contains("5%", finish.LimitText, StringComparison.Ordinal);
        finish.CancelCommand.Execute(null);
        await app.DialogsClosedAsync();
    });

    [Fact]
    public Task Funcionario_nao_ve_nem_abre_as_configuracoes_e_nao_herda_alteracoes_pendentes() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        var users = app.Get<IUserService>();
        Assert.True((await users.SaveAsync(new() { Name = "Davi", Login = "davi" }, RunningStore.EmployeePassword, RunningStore.EmployeePassword)).Succeeded);
        await app.GoToAsync(StorePage.Settings);
        var page = Assert.IsType<SettingsViewModel>(app.Shell.CurrentPage);
        page.AllowsNegativeStock = true;
        Assert.True(page.HasChanges);

        // Quem sai deixa a alteração sem gravar: ela é descartada, e não fica à espera de quem entrar depois.
        app.Shell.SignOutCommand.Execute(null);
        Assert.False(page.HasChanges);
        Assert.False(page.AllowsNegativeStock);
        await app.SignInAsync("davi", RunningStore.EmployeePassword);

        Assert.DoesNotContain(app.Shell.Items, item => item.Page is StorePage.Settings && item.IsVisible);
        Assert.IsNotType<SettingsViewModel>(app.Shell.CurrentPage);
        app.Shell.NavigateCommand.Execute(StorePage.Settings);
        await app.NotificationAsync("Seu usuário não tem acesso a esta tela.");
        Assert.IsNotType<SettingsViewModel>(app.Shell.CurrentPage);
        Assert.False(app.Get<ISettingsService>().Current.Store.AllowsNegativeStock);
    });

    /// <summary>Imagem pequena com fundo transparente, como costumam ser os logotipos.</summary>
    private static string CreateImage(string file)
    {
        const int Side = 4;
        var pixels = new byte[Side * Side * 4];
        Array.Fill(pixels, (byte)0x80);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(Side, Side, 96, 96, PixelFormats.Bgra32, null, pixels, Side * 4)));
        using var stream = File.Create(file);
        encoder.Save(stream);
        return file;
    }
}
