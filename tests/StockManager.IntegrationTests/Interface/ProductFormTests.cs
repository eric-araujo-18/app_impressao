using System.Windows.Controls.Primitives;
using System.Windows.Input;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Enums;
using LabelStudio.Presentation.ViewModels.Dialogs;
using StockManager.Desktop.ViewModels;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Interface;

/// <summary>
/// Formulário da tela de Produtos, no formato da planilha da loja: a lista no alto e, embaixo, Novo, Cadastrar e Alterar, com a entrada
/// de mercadoria "estoque atual + compras = estoque final" e o número da nota fiscal.
/// </summary>
[Collection(InterfaceGroup.Name)]
public sealed class ProductFormTests(StoreHost host)
{
    [Fact]
    public Task Cadastrar_grava_o_estoque_inicial_com_a_nota_e_nao_limpar_campos_prepara_o_proximo() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        await app.GoToAsync(StorePage.Products);
        var products = Assert.IsType<ProductsViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => products.IsEmpty, "mostrar a lista vazia");
        var form = products.Form;
        Assert.Equal(("Novo produto", true, "Estoque inicial"), (form.Heading, form.IsNew, form.QuantityLabel));
        Assert.False(form.CreateCommand.CanExecute(null));
        Assert.False(form.UpdateCommand.CanExecute(null));
        app.AssertAccessible();

        (form.Barcode, form.Name, form.Brand, form.Supplier) = ("7891234567895", "Blusa de malha", "Sol", "Malharia");
        form.Cost = 16m;
        form.ProfitPercent = 118.75m;
        Assert.Equal(35m, form.Price);
        form.Price = 36m;
        Assert.Equal(125m, form.ProfitPercent);
        (form.WholesalePrice, form.WholesaleMinimum, form.MinimumStock, form.Notes) = (30m, 6, 2, "Coleção de verão");
        (form.Quantity, form.Document) = (3, "NF 1234");
        Assert.Equal(("0 un", "+", "3 un"), (form.CurrentStockText, form.Sign, form.FinalStockText));
        form.KeepsFields = true;
        Assert.True(form.CreateCommand.CanExecute(null));

        form.CreateCommand.Execute(null);
        await app.NotificationAsync("Blusa de malha foi cadastrado com o código");
        await app.WaitForAsync(() => products.Items.Count == 1, "listar a blusa");
        var row = products.Items[0];
        Assert.Equal(
            ("7891234567895", "Sol", "Malharia", "3", "un", "R$ 16,00", "R$ 36,00", "R$ 30,00"),
            (row.Barcode, row.Brand, row.Supplier, row.Stock, row.Unit, row.Cost, row.Price, row.Wholesale));
        var saved = (await app.Get<ICatalogService>().FindAsync(row.Family.Id))!;
        Assert.Equal((6m, 2m, "Coleção de verão", 3m), (saved.WholesaleMinimum, saved.MinimumStock, saved.Notes, saved.Variations[0].Stock));

        // Com "Não limpar campos", só o código de barras fica em branco, e o próximo produto da mesma nota sai com uma leitura.
        Assert.Equal<(bool, string, string, string, decimal?)>(
            (true, string.Empty, "Blusa de malha", "NF 1234", 3m), (form.IsNew, form.Barcode, form.Name, form.Document, form.Quantity));
        Assert.False(form.CreateCommand.CanExecute(null));
        (form.Barcode, form.Name) = ("7891234567888", "Blusa de malha listrada");
        form.CreateCommand.Execute(null);
        await app.NotificationAsync("Blusa de malha listrada foi cadastrado");
        await app.WaitForAsync(() => products.Items.Count == 2, "listar as duas blusas");
        Assert.Empty(products.Selection);

        // A nota fiscal aparece nas movimentações de cada produto.
        products.SetSelection(products.Items.Where(item => item.Name == "Blusa de malha listrada").ToList());
        Assert.Equal("Blusa de malha listrada", form.Heading);
        products.ShowMovementsCommand.Execute(null);
        var movements = await app.PageAsync<MovementsViewModel>();
        await app.WaitForAsync(() => movements.Items.Count == 1, "listar a entrada da blusa listrada");
        Assert.Equal(("NF 1234", "+3"), (movements.Items[0].Document, movements.Items[0].Quantity));
        app.AssertAccessible();

        // Novo pergunta antes de descartar o que foi digitado.
        await app.GoToAsync(StorePage.Products);
        form.Notes = "Rascunho";
        products.HandleShortcut(Key.N, ModifierKeys.Control);
        await app.AnswerAsync(confirm: false);
        await app.WaitForAsync(() => !form.NewCommand.IsRunning, "manter o formulário");
        Assert.Equal("Rascunho", form.Notes);
        form.NewCommand.Execute(null);
        await app.AnswerAsync(confirm: true);
        await app.WaitForAsync(() => form.Notes.Length == 0, "limpar o formulário");
        Assert.Equal((true, string.Empty, string.Empty, (decimal?)null), (form.IsNew, form.Name, form.Document, form.Quantity));
    });

    [Fact]
    public Task Alterar_grava_os_dados_a_compra_com_a_nota_e_a_retirada() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        await app.AddAsync(SampleStore.Belt, stock: 5);
        await app.GoToAsync(StorePage.Products);
        var products = Assert.IsType<ProductsViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => products.Items.Count == 1, "listar o cinto");
        products.SetSelection(products.Items.ToList());
        var form = products.Form;
        Assert.Equal<(string, decimal?, decimal?, decimal?)>(("Cinto de couro", 61m, 129m, 111.48m), (form.Name, form.Cost, form.Price, form.ProfitPercent));
        Assert.Equal(("5 un", "Compras", false), (form.CurrentStockText, form.QuantityLabel, form.UpdateCommand.CanExecute(null)));
        Assert.False(form.CreateCommand.CanExecute(null));
        app.AssertAccessible();

        // A compra com a nota e o preço novo, gravados de uma vez.
        form.Price = 139m;
        Assert.Equal(127.87m, form.ProfitPercent);
        (form.Quantity, form.Document) = (4, "NF 998");
        Assert.Equal("9 un", form.FinalStockText);
        form.UpdateCommand.Execute(null);
        await app.NotificationAsync("Cinto de couro foi atualizado, com o estoque.");
        await app.WaitForAsync(() => products.Items is [{ Stock: "9", Price: "R$ 139,00" }], "mostrar o estoque e o preço novos");
        Assert.Equal(("9 un", (decimal?)null, string.Empty, false), (form.CurrentStockText, form.Quantity, form.Document, form.HasChanges));

        // Retirar: a quantidade sai, sem nota fiscal.
        (form.IsRemoval, form.Quantity) = (true, 2);
        Assert.Equal(("−", "Retirar", "7 un", false), (form.Sign, form.QuantityLabel, form.FinalStockText, form.UsesDocument));
        form.UpdateCommand.Execute(null);
        await app.NotificationAsync("Estoque de Cinto de couro atualizado.");
        await app.WaitForAsync(() => products.Items is [{ Stock: "7" }], "mostrar o estoque depois da retirada");
        Assert.False(form.IsRemoval);

        // Mais do que há: nada muda, e a quantidade fica no formulário para corrigir.
        (form.IsRemoval, form.Quantity) = (true, 50);
        form.UpdateCommand.Execute(null);
        await app.WaitForAsync(() => form.Error.Length > 0, "recusar a retirada maior que o estoque");
        Assert.StartsWith("Estoque insuficiente", form.Error, StringComparison.Ordinal);
        Assert.Equal<(decimal?, bool)>((50m, true), (form.Quantity, form.HasChanges));
        Assert.Equal(7, (await app.Get<ICatalogService>().FindAsync(products.Items[0].Family.Id))!.Stock);
        app.AssertAccessible();

        products.ShowMovementsCommand.Execute(null);
        var movements = await app.PageAsync<MovementsViewModel>();
        await app.WaitForAsync(() => movements.Items.Count == 3, "listar as movimentações do cinto");
        Assert.Equal("+4", Assert.Single(movements.Items, item => item.Document == "NF 998").Quantity);
        Assert.Equal("-2", Assert.Single(movements.Items, item => item.Reason == "Retirada pelo cadastro de produtos").Quantity);
    });

    [Fact]
    public Task Formulario_avisa_alteracoes_sem_gravar_e_produto_alterado_em_outro_lugar() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        var belt = await app.AddAsync(SampleStore.Belt, stock: 5);
        await app.AddAsync(SampleStore.Shirt, stock: 2);
        await app.GoToAsync(StorePage.Products);
        var products = Assert.IsType<ProductsViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => products.Items.Count == 2, "listar os produtos");
        var form = products.Form;
        ProductRow Row(string name) => products.Items.Single(item => item.Name == name);

        // Produto com tamanhos e cores: o código de barras e a entrada ficam em cada variação.
        products.SetSelection(new[] { Row("Camiseta básica") });
        Assert.Equal((false, "Em cada tamanho e cor", "4 variações"), (form.IsSimple, form.BarcodeWatermark, Row("Camiseta básica").Barcode));
        Assert.Contains("4 tamanhos e cores", form.HeadingNote, StringComparison.Ordinal);
        Assert.True(form.EnterStockCommand.CanExecute(null));
        app.AssertAccessible();

        // Escolher outro produto não descarta o que foi digitado.
        products.SetSelection(new[] { Row("Cinto de couro") });
        form.Name = "Cinto de couro marrom";
        products.SetSelection(new[] { Row("Camiseta básica") });
        Assert.Equal("Cinto de couro marrom", form.Name);
        Assert.StartsWith("O formulário tem alterações sem gravar em Cinto de couro.", form.PendingText, StringComparison.Ordinal);
        app.AssertAccessible();

        // Uma venda muda só o saldo: o formulário acompanha sem perder o que foi digitado.
        products.SetSelection(new[] { Row("Cinto de couro") });
        Assert.Empty(form.PendingText);
        var product = (await app.Get<ICatalogService>().FindAsync(belt.Id))!.Variations[0];
        Assert.True((await app.Get<IStockService>().RegisterAsync(new(product.Id, StockMovementKind.Withdrawal, 1, "Teste"))).Succeeded);
        products.HandleShortcut(Key.F5, ModifierKeys.None);
        await app.WaitForAsync(() => form.CurrentStockText == "4 un", "atualizar o estoque atual");
        Assert.Equal(("Cinto de couro marrom", string.Empty), (form.Name, form.PendingText));

        // Alterado em outra janela: o formulário avisa e não grava por cima.
        var elsewhere = (await app.Get<ICatalogService>().FindAsync(belt.Id))!;
        elsewhere.Price = 150m;
        Assert.True((await app.Get<ICatalogService>().SaveAsync(elsewhere)).Succeeded);
        products.HandleShortcut(Key.F5, ModifierKeys.None);
        await app.WaitForAsync(() => form.PendingText.Length > 0, "avisar da alteração feita em outro lugar");
        Assert.StartsWith("Cinto de couro foi alterado em outra janela", form.PendingText, StringComparison.Ordinal);
        form.UpdateCommand.Execute(null);
        await app.WaitForAsync(() => form.Error.Length > 0, "recusar a gravação por cima");
        Assert.StartsWith("Este produto foi alterado em outra janela ou no LabelStudio", form.Error, StringComparison.Ordinal);
        var stored = (await app.Get<ICatalogService>().FindAsync(belt.Id))!;
        Assert.Equal<(string, decimal?)>(("Cinto de couro", 150m), (stored.Name, stored.Price));

        form.NewCommand.Execute(null);
        await app.AnswerAsync(confirm: true);
        await app.WaitForAsync(() => form.IsNew, "descartar o que foi digitado");
        Assert.Empty(products.Selection);
        products.SetSelection(new[] { Row("Cinto de couro") });
        Assert.Equal<(decimal?, string, string)>((150m, string.Empty, string.Empty), (form.Price, form.PendingText, form.Error));
    });

    [Fact]
    public Task Funcionario_registra_a_compra_sem_ver_custos_e_pede_autorizacao_para_alterar() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        var belt = await app.AddAsync(SampleStore.Belt, stock: 5);
        var users = app.Get<IUserService>();
        Assert.True((await users.SaveAsync(new() { Name = "Davi", Login = "davi" }, RunningStore.EmployeePassword, RunningStore.EmployeePassword)).Succeeded);
        app.Shell.SignOutCommand.Execute(null);
        await app.SignInAsync("davi", RunningStore.EmployeePassword);

        await app.GoToAsync(StorePage.Products);
        var products = Assert.IsType<ProductsViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => products.Items.Count == 1, "listar o cinto");
        products.SetSelection(products.Items.ToList());
        var form = products.Form;
        Assert.False(form.ShowsCosts);
        var headers = app.Find<DataGridColumnHeader>().Select(header => header.Content as string).ToList();
        Assert.Contains("Varejo", headers);
        Assert.DoesNotContain("Compra", headers);
        app.AssertAccessible();

        // Entrada de mercadoria: o funcionário pode, sem pedir a ninguém.
        (form.Quantity, form.Document) = (2, "NF 55");
        form.UpdateCommand.Execute(null);
        await app.NotificationAsync("Estoque de Cinto de couro atualizado.");
        await app.WaitForAsync(() => products.Items is [{ Stock: "7" }], "mostrar a entrada");

        // Alterar o produto pede a autorização de quem pode, e o preço de compra, que ele não vê, fica como estava.
        form.Price = 140m;
        form.UpdateCommand.Execute(null);
        var authorization = await app.DialogAsync<AuthorizationDialogViewModel>();
        Assert.StartsWith("Davi não tem permissão para alterar produtos.", authorization.Message, StringComparison.Ordinal);
        (authorization.Login, authorization.Password) = ("carla", RunningStore.AdminPassword);
        authorization.ConfirmCommand.Execute(null);
        await app.NotificationAsync("Cinto de couro foi atualizado.");
        var saved = (await app.Get<ICatalogService>().FindAsync(belt.Id))!;
        Assert.Equal<(decimal?, decimal?, decimal)>((140m, 61m, 7m), (saved.Price, saved.Cost, saved.Stock));
    });
}
