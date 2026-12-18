using LabelStudio.Application.Editing;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Desktop.ViewModels;
using LabelStudio.Domain.Entities;
using LabelStudio.Infrastructure.Storage;
using LabelStudio.IntegrationTests.Support;

namespace LabelStudio.IntegrationTests.Interface;

/// <summary>Pedidos de etiquetas feitos no StockManager e atendidos pelo LabelStudio.</summary>
[Collection(InterfaceGroup.Name)]
public sealed class LabelRequestTests(InterfaceHost host)
{
    [Fact]
    public Task Pedido_com_o_LabelStudio_aberto_espera_a_janela_fechar_preenche_as_etiquetas_e_pode_ser_desfeito() => host.RunAsync(async app =>
    {
        var shirt = await AddAsync(app, SampleProducts.Shirt);

        // A promoção é cadastrada no StockManager, que vê o produto completo.
        var family = await app.Get<ICatalogService>().SaveAsync(new ProductFamily
        {
            Name = "Calça jeans reta",
            Price = 189.90m,
            PromotionalPrice = 149.90m,
            Variations = [new() { Size = "42", Color = "Preta" }],
        });
        Assert.True(family.Succeeded, family.ErrorMessage);
        var pants = family.Value!.Variations[0];
        var session = app.Get<LabelEditingSession>();
        var before = session.Document;

        // Com uma janela aberta, o pedido espera: ela usa a etiqueta atual.
        app.Shell.ShowShortcutsCommand.Execute(null);
        var shortcuts = await app.DialogAsync<ShortcutsDialogViewModel>();
        await SendAsync(app, new() { ProductPublicId = shirt.PublicId, Quantity = 2 }, new() { ProductPublicId = pants.PublicId, Quantity = 1, UsesPromotionalPrice = true });
        await app.Shell.OnCalledAsync();
        await app.NotificationAsync("Termine o que está fazendo e clique em Receber.");
        Assert.Same(before, session.Document);
        shortcuts.CancelCommand.Execute(null);
        await app.DialogsClosedAsync();

        Find(app, "Receber").ActCommand.Execute(null);
        await app.NotificationAsync("Chegaram 3 etiquetas do StockManager.");
        Assert.Equal(AppPage.Editor, Assert.Single(app.Shell.Items, item => item.IsCurrent).Page);
        Assert.Equal([shirt.Name, shirt.Name, pants.Name], session.Document.Contents.Select(content => content.ProductName));
        Assert.Equal(149.90m, session.Document.Contents[2].Price);
        Assert.Equal(3, session.PrintableDocument.LabelsPerCopy);
        await app.CheckedAsync();
        app.AssertAccessible();

        // O pedido é atendido uma vez só.
        await app.Shell.OnCalledAsync();
        Assert.Equal(3, session.Document.Contents.Count);

        Find(app, "Desfazer").ActCommand.Execute(null);
        Assert.Equal(before.Contents, session.Document.Contents);
    });

    [Fact]
    public async Task Pedido_feito_com_o_LabelStudio_fechado_aparece_ao_abrir()
    {
        using var folder = new TemporaryFolder();
        Product belt;
        using (var store = new AppFixture(folder.Path, SingleInstance.StockManager))
        {
            await store.Get<IDatabaseInitializer>().InitializeAsync(AppFixture.Token);
            var saved = await store.Get<IProductService>().SaveAsync(SampleProducts.Belt, AppFixture.Token);
            Assert.True(saved.Succeeded, saved.ErrorMessage);
            belt = saved.Value!;
            await store.Get<ILabelRequestRepository>().ReplaceAsync(
                new LabelRequest { CreatedAtUtc = DateTime.UtcNow, Items = [new() { ProductPublicId = belt.PublicId, Quantity = 1 }] },
                AppFixture.Token);
        }

        await host.RunAsync(folder, async app =>
        {
            await app.NotificationAsync("Chegou 1 etiqueta do StockManager.");
            var session = app.Get<LabelEditingSession>();
            Assert.Equal([belt.Name], session.Document.Contents.Select(content => content.ProductName));
            Assert.Equal(AppPage.Editor, Assert.Single(app.Shell.Items, item => item.IsCurrent).Page);
        });
    }

    private static async Task<Product> AddAsync(RunningApp app, Product product)
    {
        var saved = await app.Get<IProductService>().SaveAsync(product);
        Assert.True(saved.Succeeded, saved.ErrorMessage);
        return saved.Value!;
    }

    /// <summary>O que o StockManager grava antes de chamar o LabelStudio.</summary>
    private static Task SendAsync(RunningApp app, params LabelRequestItem[] items) =>
        app.Get<ILabelRequestRepository>().ReplaceAsync(new LabelRequest { CreatedAtUtc = DateTime.UtcNow, Items = [.. items] });

    private static Notification Find(RunningApp app, string action) =>
        app.Get<NotificationService>().Items.Last(notification => notification.ActionText == action);
}
