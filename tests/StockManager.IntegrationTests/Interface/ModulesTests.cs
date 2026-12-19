using System.Windows.Input;
using LabelStudio.Application.Services;
using StockManager.Desktop.ViewModels;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Interface;

/// <summary>Barra de módulos do alto, na ordem do sistema que a loja usava, com as abas de cada módulo.</summary>
[Collection(InterfaceGroup.Name)]
public sealed class ModulesTests(StoreHost host)
{
    [Fact]
    public Task Modulos_voltam_a_ultima_tela_usada_e_escondem_o_que_a_pessoa_nao_usa() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        var shell = app.Shell;
        NavigationModule Module(string title) => shell.Modules.Single(module => module.Title == title);
        IEnumerable<string> Tabs(string title) => Module(title).Pages.Where(page => page.IsVisible).Select(page => page.Title);
        Assert.Equal(
            ["Início", "Produtos", "Vendas", "Clientes", "A Receber", "Consultas", "Caixa", "Etiquetas", "Ajustes"],
            shell.Modules.Select(module => module.Title));

        // Sem categorias, Produtos é uma tela só, sem abas.
        Assert.Equal(["Produtos"], Tabs("Produtos"));
        Assert.False(Module("Produtos").HasTabs);

        // Cada módulo abre na última tela usada nele.
        shell.OpenModuleCommand.Execute(Module("Vendas"));
        await app.PageAsync<CheckoutViewModel>();
        Assert.Same(Module("Vendas"), shell.CurrentModule);
        Assert.True(Module("Vendas").HasTabs);
        await app.GoToAsync(StorePage.Sales);
        shell.OpenModuleCommand.Execute(Module("Produtos"));
        await app.PageAsync<ProductsViewModel>();
        shell.OpenModuleCommand.Execute(Module("Vendas"));
        await app.PageAsync<SalesViewModel>();
        app.AssertAccessible();

        // Ligar as categorias traz a aba de volta.
        await app.Get<ISettingsService>().UpdateAsync(settings => settings with { Store = settings.Store with { UsesCategories = true } });
        await app.WaitForAsync(() => Module("Produtos").HasTabs, "mostrar a aba Categorias");
        Assert.Equal(["Produtos", "Categorias"], Tabs("Produtos"));

        // O funcionário vê só o que pode usar: em Ajustes, as cópias de segurança; em Consultas, nada de relatórios.
        var users = app.Get<IUserService>();
        Assert.True((await users.SaveAsync(new() { Name = "Davi", Login = "davi" }, RunningStore.EmployeePassword, RunningStore.EmployeePassword)).Succeeded);
        shell.SignOutCommand.Execute(null);
        await app.SignInAsync("davi", RunningStore.EmployeePassword);
        Assert.Equal(["Cópias de segurança"], Tabs("Ajustes"));
        Assert.False(Module("Ajustes").HasTabs);
        Assert.Equal(["Estoque atual", "Entradas e saídas"], Tabs("Consultas"));
        Assert.Equal(["Caixa"], Tabs("Caixa"));

        // A tecla Alt com o número do módulo leva a ele: Alt+7 é o Caixa.
        Assert.True(shell.HandleShortcut(Key.D7, ModifierKeys.Alt));
        await app.PageAsync<CashViewModel>();
        Assert.True(shell.HandleShortcut(Key.D5, ModifierKeys.Alt));
        await app.PageAsync<ReceivablesViewModel>();
        app.AssertAccessible();
        shell.OpenModuleCommand.Execute(Module("Ajustes"));
        await app.PageAsync<BackupsViewModel>();
        app.AssertAccessible();
    });
}
