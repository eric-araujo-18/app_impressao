using LabelStudio.Application.Services;
using LabelStudio.Application.UseCases;
using LabelStudio.Domain.Validators;
using LabelStudio.Infrastructure.Storage;
using StockManager.Desktop.ViewModels;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Interface;

/// <summary>Tela de Etiquetas: a lista montada no StockManager chega ao LabelStudio com as opções de preço escolhidas.</summary>
[Collection(InterfaceGroup.Name)]
public sealed class LabelsTests(StoreHost host)
{
    [Fact]
    public Task Lista_montada_pelo_leitor_chega_ao_LabelStudio_sem_o_preco_de_atacado() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        var wholesale = SampleStore.Belt;
        (wholesale.WholesalePrice, wholesale.WholesaleMinimum) = (99m, 6);
        var belt = await app.AddAsync(wholesale, stock: 4);
        await app.AddAsync(SampleStore.Shirt, stock: 2);
        var beltCode = (await app.Get<ICatalogService>().FindAsync(belt.Id))!.Variations[0].Barcode;

        await app.GoToAsync(StorePage.Labels);
        var labels = Assert.IsType<LabelsViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => labels.Finder.Matches.Count == 5, "listar os produtos");
        Assert.Equal("Lista vazia", labels.TotalText);
        Assert.False(labels.SendCommand.CanExecute(null));
        app.AssertAccessible();

        // Pelo leitor: o código e Enter. A segunda leitura soma na mesma linha.
        labels.Quantity = 3;
        labels.Finder.Query = beltCode;
        Assert.True(await labels.AddTypedAsync());
        Assert.Equal(1m, labels.Quantity);
        labels.Finder.Query = beltCode;
        Assert.True(await labels.AddTypedAsync());
        var beltRow = Assert.Single(labels.Rows);
        Assert.Equal((4m, "R$ 129,00", "R$ 99,00"), (beltRow.Quantity, beltRow.PriceText, beltRow.WholesaleText));

        // Pela pesquisa: com vários encontrados, a escolha é na lista.
        labels.Finder.Query = "camiseta";
        Assert.False(await labels.AddTypedAsync());
        Assert.Equal(4, labels.Finder.Matches.Count);
        labels.AddMatchCommand.Execute(labels.Finder.Matches[0]);
        Assert.Equal("2 produtos · 5 etiquetas", labels.TotalText);
        Assert.Equal(("R$ 59,90", "—"), (labels.Rows[1].PriceText, labels.Rows[1].WholesaleText));

        labels.HidesWholesalePrice = true;
        Assert.Equal("—", beltRow.WholesaleText);
        app.AssertAccessible();

        // Mais que o limite de uma vez não segue para o LabelStudio.
        beltRow.Quantity = LabelDocumentValidator.MaxContents;
        labels.SendCommand.Execute(null);
        await app.WaitForAsync(() => labels.Error.Length > 0, "recusar a lista grande");
        Assert.StartsWith("A lista tem 2.001 etiquetas", labels.Error, StringComparison.Ordinal);
        Assert.Equal(0, app.Desk.Calls);
        beltRow.Quantity = 4;

        labels.SendCommand.Execute(null);
        await app.NotificationAsync("5 etiquetas enviadas ao LabelStudio");
        Assert.Empty(labels.Rows);
        Assert.Empty(labels.Error);
        Assert.Equal(1, app.Desk.Calls);

        // A lista enviada pode voltar, para corrigir ou mandar de novo.
        app.Get<NotificationService>().Items.Last(item => item.ActionText == "Recuperar a lista").ActCommand.Execute(null);
        Assert.Equal("2 produtos · 5 etiquetas", labels.TotalText);

        using var labelStudio = new AppFixture(app.Location.DataDirectory, SingleInstance.LabelStudio, app.Clock);
        await labelStudio.Get<StartupUseCase>().ExecuteAsync(AppFixture.Token);
        var contents = await labelStudio.Get<ILabelRequestService>().TakeAsync(AppFixture.Token);
        Assert.Equal(5, contents.Count);
        Assert.Equal(4, contents.Count(content => content.ProductName == "Cinto de couro"));
        Assert.All(contents, content => Assert.Null(content.WholesalePrice));
        Assert.Equal([129m, 59.90m], contents.Select(content => content.Price).Distinct());

        // Quem sai deixa a lista vazia para a próxima pessoa.
        app.Shell.SignOutCommand.Execute(null);
        Assert.Empty(labels.Rows);
    });

    [Fact]
    public Task Botao_Etiquetas_leva_os_produtos_marcados_e_os_desativados_saem_da_lista() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        var shirt = await app.AddAsync(SampleStore.Shirt, stock: 3);
        await app.AddAsync(SampleStore.Belt, stock: 1);

        await app.GoToAsync(StorePage.Stock);
        var stock = Assert.IsType<StockViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => stock.Items.Count == 5, "listar o estoque");
        stock.SetSelection(stock.Items.Where(row => row.Product.Name == "Camiseta básica").ToList());
        stock.PrintLabelsCommand.Execute(null);
        var labels = await app.PageAsync<LabelsViewModel>();
        Assert.Equal("4 produtos · 4 etiquetas", labels.TotalText);
        labels.MatchStockCommand.Execute(null);
        Assert.Equal("4 produtos · 12 etiquetas", labels.TotalText);

        // A camiseta é desativada em outra tela: ao voltar, ela sai da lista, com aviso.
        var saved = (await app.Get<ICatalogService>().FindAsync(shirt.Id))!;
        saved.IsActive = false;
        Assert.True((await app.Get<ICatalogService>().SaveAsync(saved)).Succeeded);
        await app.GoToAsync(StorePage.Home);
        await app.GoToAsync(StorePage.Labels);
        await app.NotificationAsync("4 produtos saíram da lista de etiquetas");
        Assert.Empty(labels.Rows);
        Assert.Equal("Lista vazia", labels.TotalText);
    });
}
