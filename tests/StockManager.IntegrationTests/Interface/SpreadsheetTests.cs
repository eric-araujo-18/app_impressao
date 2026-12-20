using System.Text;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.ViewModels;
using StockManager.Desktop.ViewModels.Dialogs;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Interface;

/// <summary>Tela de importar e exportar: modelo, associação de colunas, prévia e planilhas exportadas.</summary>
[Collection(InterfaceGroup.Name)]
public sealed class SpreadsheetTests(StoreHost host)
{
    private static ImportOption Products => ExchangeViewModel.ImportOptions.Single(option => option.Kind == ImportKind.Products);

    private static ImportOption Customers => ExchangeViewModel.ImportOptions.Single(option => option.Kind == ImportKind.Customers);

    [Fact]
    public Task Importa_produtos_depois_da_previa_e_exporta_as_planilhas() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        await app.AddAsync(SampleStore.Belt, stock: 5);
        await app.GoToAsync(StorePage.Exchange);
        var page = Assert.IsType<ExchangeViewModel>(app.Shell.CurrentPage);
        Assert.StartsWith("Produtos, estoque e itens vendidos saem com os custos", page.CostsNote, StringComparison.Ordinal);
        app.AssertAccessible();

        var folder = Path.Combine(app.Location.DataDirectory, "Planilhas");
        Directory.CreateDirectory(folder);
        app.Desk.NextPath = Path.Combine(folder, "modelo");
        page.SaveTemplateCommand.Execute(Products);
        await app.NotificationAsync("Modelo gravado.");
        var template = XlsxReader.Read(await File.ReadAllBytesAsync(Path.Combine(folder, "modelo.xlsx"))).Value!;
        Assert.Equal(["Identificador", "Código do produto", "Nome"], template.Headers.Take(3));
        Assert.Equal(("Produtos", 3), (template.Sheet, template.Rows.Count));

        // As colunas com nomes conhecidos já vêm associadas; a última não é de nenhum campo.
        var file = Path.Combine(folder, "produtos.csv");
        await File.WriteAllTextAsync(file, "Produto;Preço;Tamanho;Cor;Qtd;Coluna extra\nCamisa polo;79,90;P;Azul;4;x\nCamisa polo;79,90;M;Azul;muitas;y\n", Encoding.UTF8);
        app.Desk.NextPath = file;
        page.ImportCommand.Execute(Products);
        var dialog = await app.DialogAsync<ImportDialogViewModel>();
        Assert.Equal("produtos.csv · 2 linhas · UTF-8 · separador ponto e vírgula", dialog.FileText);
        Assert.Equal(["Nome", "Preço de venda", "Tamanho", "Cor", "Estoque", "Não importar"], dialog.Columns.Select(column => column.Field.Name));
        Assert.Equal("x · y", dialog.Columns[5].Sample);
        app.AssertAccessible();

        // Um campo vem de uma coluna só: escolhê-lo em outra tira da anterior.
        var name = dialog.FieldChoices.Single(choice => choice.Value == ImportFields.Product.Name);
        dialog.Columns[5].Field = name;
        Assert.False(dialog.Columns[0].IsImported);
        dialog.Columns[0].Field = name;
        Assert.False(dialog.Columns[5].IsImported);

        // A prévia mostra a linha com erro, e nada pode ser importado enquanto ela existir.
        dialog.PreviewCommand.Execute(null);
        await app.WaitForAsync(() => dialog.IsPreviewing, "mostrar a prévia");
        Assert.Equal("2 linhas: 1 nova · 1 com erro", dialog.SummaryText);
        Assert.False(dialog.ImportCommand.CanExecute(null));
        Assert.Equal(PreviewFilter.Problems, dialog.Filter.Value);
        var error = Assert.Single(dialog.Rows);
        Assert.Equal((3, "Erro"), (error.Line, error.Status));
        Assert.Contains("\"Estoque\" deveria ser um número", error.Problems, StringComparison.Ordinal);
        app.AssertAccessible();

        // Sem a coluna do estoque, as duas linhas entram.
        dialog.BackCommand.Execute(null);
        dialog.Columns[4].Field = dialog.FieldChoices[0];
        dialog.PreviewCommand.Execute(null);
        await app.WaitForAsync(() => dialog.IsPreviewing, "refazer a prévia");
        Assert.Equal("2 linhas: 2 novas", dialog.SummaryText);
        Assert.Equal(2, dialog.Rows.Count);
        dialog.ImportCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.NotificationAsync("Importação concluída: 2 linhas incluídas.");
        var families = (await app.Get<ICatalogService>().SearchAsync(new CatalogFilter(), PageRequest.All)).Items;
        Assert.Equal(["Camisa polo", "Cinto de couro"], families.Select(family => family.Name).Order());
        Assert.All(families.Single(family => family.Name == "Camisa polo").Variations, variation => Assert.Equal(0, variation.Stock));

        app.Desk.NextPath = Path.Combine(folder, "exportados");
        page.ExportCommand.Execute(ExchangeViewModel.RegisterExports.Single(option => option.Kind == ExportKind.Products));
        await app.NotificationAsync("Planilha de produtos gravada, com 3 linhas.");
        Assert.Contains(ExportedSheet.Read(await File.ReadAllBytesAsync(Path.Combine(folder, "exportados.xlsx"))).Rows, row => row.Cells.Contains("Camisa polo"));

        page.Period.Option = PeriodFilter.Options.Single(option => option.Value == PeriodKind.Yesterday);
        app.Desk.NextPath = Path.Combine(folder, "vendas");
        page.ExportCommand.Execute(ExchangeViewModel.PeriodExports.Single(option => option.Kind == ExportKind.Sales));
        await app.NotificationAsync("Planilha de vendas gravada, sem nenhuma linha");
        Assert.True(File.Exists(Path.Combine(folder, "vendas.xlsx")));
    });

    [Fact]
    public Task Importa_produtos_da_planilha_do_Excel_com_titulo_em_cima() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        await app.GoToAsync(StorePage.Exchange);
        var page = Assert.IsType<ExchangeViewModel>(app.Shell.CurrentPage);

        // Planilha da loja: um título na primeira linha, o cabeçalho na segunda e o código de barras como texto, com o zero na frente.
        var sheet = new XlsxSheet("Estoque", ["Controle de estoque da loja", string.Empty, string.Empty, string.Empty], textColumns: [0]);
        sheet.Add("Código de barras", "Produto", "Valor unit. varejo", "Estoque");
        sheet.Add("0789000000011", "Boné aba reta", "49,90", "3");
        sheet.Add("0789000000028", "Meia esportiva", "12,50", "10");
        var file = Path.Combine(app.Location.DataDirectory, "estoque da loja.xlsx");
        await File.WriteAllBytesAsync(file, sheet.ToFile("Estoque").Content);
        app.Desk.NextPath = file;
        page.ImportCommand.Execute(Products);
        var dialog = await app.DialogAsync<ImportDialogViewModel>();
        Assert.Equal("estoque da loja.xlsx · 2 linhas · aba \"Estoque\" · cabeçalho na linha 2", dialog.FileText);
        Assert.Equal(["Código de barras", "Nome", "Preço de venda", "Estoque"], dialog.Columns.Select(column => column.Field.Name));
        app.AssertAccessible();

        dialog.PreviewCommand.Execute(null);
        await app.WaitForAsync(() => dialog.IsPreviewing, "mostrar a prévia");
        Assert.Equal("2 linhas: 2 novas", dialog.SummaryText);
        Assert.Equal([3, 4], dialog.Rows.Select(row => row.Line));
        dialog.ImportCommand.Execute(null);
        await app.DialogsClosedAsync();
        await app.NotificationAsync("Importação concluída: 2 linhas incluídas.");
        var families = (await app.Get<ICatalogService>().SearchAsync(new CatalogFilter(), PageRequest.All)).Items;
        var cap = Assert.Single(families.Single(family => family.Name == "Boné aba reta").Variations);
        Assert.Equal(("0789000000011", 3m), (cap.Barcode, cap.Stock));
        Assert.Equal(12.5m, families.Single(family => family.Name == "Meia esportiva").Price);
    });

    [Fact]
    public Task Funcionario_precisa_da_permissao_e_pede_autorizacao_para_importar_produtos() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        var users = app.Get<IUserService>();
        Assert.True((await users.SaveAsync(new() { Name = "Davi", Login = "davi" }, RunningStore.EmployeePassword, RunningStore.EmployeePassword)).Succeeded);
        app.Shell.SignOutCommand.Execute(null);
        await app.SignInAsync("davi", RunningStore.EmployeePassword);
        Assert.DoesNotContain(app.Shell.Items, item => item.Page is StorePage.Exchange && item.IsVisible);

        await app.Get<ISettingsService>().UpdateAsync(settings => settings with
        {
            Store = settings.Store with { EmployeePermissions = [.. AccessRules.EmployeeDefaults, AccessRight.ExchangeData] },
        });
        app.Shell.SignOutCommand.Execute(null);
        await app.SignInAsync("davi", RunningStore.EmployeePassword);
        await app.GoToAsync(StorePage.Exchange);
        var page = Assert.IsType<ExchangeViewModel>(app.Shell.CurrentPage);
        Assert.StartsWith("Seu usuário não vê custos", page.CostsNote, StringComparison.Ordinal);

        // Produtos pedem também a permissão de alterar produtos: sem autorização, nem a planilha é pedida.
        app.Desk.NextPath = null;
        page.ImportCommand.Execute(Products);
        var authorization = await app.DialogAsync<AuthorizationDialogViewModel>();
        Assert.Contains("importar produtos", authorization.Message, StringComparison.Ordinal);
        authorization.CancelCommand.Execute(null);
        await app.DialogsClosedAsync();

        // Clientes ele pode cadastrar.
        var file = Path.Combine(app.Location.DataDirectory, "clientes.csv");
        await File.WriteAllTextAsync(file, "Nome;WhatsApp\nBia Lima;(85) 98888-7777\n", Encoding.UTF8);
        app.Desk.NextPath = file;
        page.ImportCommand.Execute(Customers);
        var dialog = await app.DialogAsync<ImportDialogViewModel>();
        dialog.PreviewCommand.Execute(null);
        await app.WaitForAsync(() => dialog.IsPreviewing, "mostrar a prévia");
        Assert.Equal("Cliente novo.", Assert.Single(dialog.Rows).Details);
        dialog.ImportCommand.Execute(null);
        await app.NotificationAsync("Importação concluída: 1 linha incluída.");
        Assert.Equal("85988887777", Assert.Single((await app.Get<ICustomerService>().SearchAsync(null, PageRequest.All)).Items).WhatsApp);
    });
}
