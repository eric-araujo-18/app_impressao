using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Application.Services;
using LabelStudio.Application.UseCases;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.IntegrationTests.Support;

namespace LabelStudio.IntegrationTests.Persistence;

/// <summary>Produtos, modelos, impressoras, preferências e rascunho gravados em SQLite.</summary>
public sealed class CatalogPersistenceTests : IAsyncLifetime
{
    private readonly AppFixture _app = new();

    private static CancellationToken Token => AppFixture.Token;

    public async ValueTask InitializeAsync() => await _app.Get<StartupUseCase>().ExecuteAsync(Token);

    public ValueTask DisposeAsync()
    {
        _app.Dispose();
        return ValueTask.CompletedTask;
    }

    private async Task<Product> AddProductAsync(string name, string code = "", string color = "", decimal? price = null)
    {
        var result = await _app.Get<IProductService>().SaveAsync(new Product { Name = name, Code = code, Color = color, Price = price }, Token);
        Assert.True(result.Succeeded, result.ErrorMessage);
        return result.Value!;
    }

    [Theory]
    [InlineData("calca", "Calça jeans")]
    [InlineData("CALÇA", "Calça jeans")]
    [InlineData("jeans azul", "Calça jeans")]
    [InlineData("tenis", "Tênis 100% couro")]
    [InlineData("100%", "Tênis 100% couro")]
    [InlineData("TEN_01", "Tênis 100% couro")]
    public async Task Pesquisa_ignora_acentos_maiusculas_e_ordem_das_palavras(string query, string expected)
    {
        await AddProductAsync("Calça jeans", "CAL-01", "Azul");
        await AddProductAsync("Tênis 100% couro", "TEN_01", "Preto");
        await AddProductAsync("Boné", "BON001", "Verde");
        Assert.Equal(expected, Assert.Single(await _app.Get<IProductService>().SearchAsync(query, Token)).Name);
    }

    [Fact]
    public async Task Lista_em_ordem_alfabetica_sem_separar_os_acentuados()
    {
        foreach (var name in new[] { "Óculos", "boné", "Zíper", "Água", "Camisa" })
        {
            await AddProductAsync(name);
        }

        var names = (await _app.Get<IProductService>().SearchAsync(null, Token)).Select(product => product.Name);
        Assert.Equal(["Água", "boné", "Camisa", "Óculos", "Zíper"], names);
    }

    [Fact]
    public async Task Preco_e_gravado_sem_erro_de_arredondamento()
    {
        foreach (var price in new[] { 0.1m, 0.29m, 19.99m, 1234567.89m, Product.MaxPrice })
        {
            var saved = await AddProductAsync($"Produto {price}", price: price);
            Assert.Equal(price, Assert.Single(await _app.Get<IProductService>().GetByIdsAsync([saved.Id], Token)).Price);
        }
    }

    [Fact]
    public async Task Editar_duplicar_e_excluir_produtos()
    {
        var service = _app.Get<IProductService>();
        var product = await AddProductAsync("Camiseta", "CAM-01", price: 50);
        product.Price = 45;
        await service.SaveAsync(product, Token);

        var copy = (await service.DuplicateAsync(product.Id, Token)).Value!;
        Assert.Equal("Camiseta (cópia)", copy.Name);
        Assert.Equal(45, copy.Price);

        await service.DeleteAsync([product.Id], Token);
        Assert.Equal(copy.Id, Assert.Single(await service.SearchAsync(null, Token)).Id);
    }

    [Fact]
    public async Task Selecao_de_varios_produtos_mantem_a_ordem_escolhida()
    {
        var first = await AddProductAsync("A");
        var second = await AddProductAsync("B");
        var third = await AddProductAsync("C");
        var selected = await _app.Get<IProductService>().GetByIdsAsync([third.Id, first.Id, 9999, second.Id], Token);
        Assert.Equal(["C", "A", "B"], selected.Select(product => product.Name));
    }

    [Fact]
    public async Task Modelo_e_gravado_com_todos_os_elementos_e_ajustes()
    {
        var service = _app.Get<ITemplateService>();
        var template = (await service.GetAllAsync(Token))[0].Duplicate("Meu modelo");
        template.LabelsPerComposition = 3;
        template.Arrangement = LabelArrangement.Stacked;
        template.PreferredSpeedIps = 2;
        template.PreferredDarkness = 12;
        template.Elements[0].FontFamily = "Segoe UI";
        template.Elements[0].LetterSpacingPt = 0.5;
        template.Elements[0].Highlight = ElementHighlight.Inverted;
        Assert.True((await service.SaveAsync(template, Token)).Succeeded);

        var loaded = (await service.FindAsync(template.Id, Token))!;
        Assert.Equal(
            LabelDocumentSerializer.Serialize(template.ToDocument()),
            LabelDocumentSerializer.Serialize(loaded.ToDocument()));
        Assert.Equal((2, 12), (loaded.PreferredSpeedIps, loaded.PreferredDarkness));
    }

    [Fact]
    public async Task Regravar_um_modelo_substitui_os_elementos()
    {
        var service = _app.Get<ITemplateService>();
        var template = (await service.GetAllAsync(Token))[0];
        var originalCount = template.Elements.Count;
        template.Elements.RemoveAt(0);
        template.Elements[0].XMm = 1.25;
        var result = await service.SaveAsync(template, Token);
        Assert.True(result.Succeeded, result.ErrorMessage);

        var loaded = (await service.FindAsync(template.Id, Token))!;
        Assert.Equal(originalCount - 1, loaded.Elements.Count);
        Assert.Equal(1.25, loaded.Elements[0].XMm);
    }

    [Fact]
    public async Task Mesma_etiqueta_pode_ser_salva_em_dois_modelos()
    {
        var service = _app.Get<ITemplateService>();
        var original = (await service.GetAllAsync(Token))[0];
        var other = new LabelTemplate { Name = "Salvar como" };
        other.ApplyDocument(original.ToDocument());
        Assert.True((await service.SaveAsync(other, Token)).Succeeded);
        Assert.Equal(original.Elements.Count, (await service.FindAsync(original.Id, Token))!.Elements.Count);
        Assert.Equal(original.Elements.Count, (await service.FindAsync(other.Id, Token))!.Elements.Count);
    }

    [Fact]
    public async Task Nomes_de_modelos_sao_unicos_mesmo_com_outra_acentuacao()
    {
        var service = _app.Get<ITemplateService>();
        var template = (await service.GetAllAsync(Token)).Single(item => item.Name == "Etiqueta de preço");
        Assert.False((await service.SaveAsync(template.Duplicate("ETIQUETA DE PRECO"), Token)).Succeeded);
        Assert.Equal("Etiqueta de preço 2", await service.GetAvailableNameAsync("Etiqueta de preço", Token));
    }

    [Fact]
    public async Task Renomear_e_excluir_modelos()
    {
        var service = _app.Get<ITemplateService>();
        var template = (await service.GetAllAsync(Token))[0];
        Assert.True((await service.RenameAsync(template.Id, "Novo nome", Token)).Succeeded);
        Assert.Equal("Novo nome", (await service.FindAsync(template.Id, Token))!.Name);
        await service.DeleteAsync(template.Id, Token);
        Assert.Null(await service.FindAsync(template.Id, Token));
    }

    [Fact]
    public async Task Modelo_exportado_pode_ser_importado_mais_de_uma_vez()
    {
        var template = (await _app.Get<ITemplateService>().GetAllAsync(Token))[0];
        var file = Path.Combine(_app.BaseDirectory, "modelo" + TemplateFileUseCase.FileExtension);
        await TemplateFileUseCase.ExportAsync(template, file, Token);

        var import = _app.Get<TemplateFileUseCase>();
        var first = (await import.ImportAsync(file, Token)).Value!;
        var second = (await import.ImportAsync(file, Token)).Value!;
        Assert.Equal(template.Name + " 2", first.Name);
        Assert.Equal(template.Name + " 3", second.Name);
        Assert.Equal(template.Elements.Select(element => element.Bounds), second.Elements.Select(element => element.Bounds));
    }

    [Theory]
    [InlineData("")]
    [InlineData("não é um modelo")]
    [InlineData("{\"Format\":\"Outro\"}")]
    [InlineData("{\"Format\":\"LabelStudio.Modelo\",\"Version\":99}")]
    public async Task Arquivo_que_nao_e_um_modelo_e_recusado(string content)
    {
        var file = Path.Combine(_app.BaseDirectory, "invalido.lsmodelo");
        await File.WriteAllTextAsync(file, content, Token);
        var result = await _app.Get<TemplateFileUseCase>().ImportAsync(file, Token);
        Assert.False(result.Succeeded);
        Assert.NotEmpty(result.ErrorMessage);
    }

    [Fact]
    public async Task Preferencias_sao_gravadas_a_cada_alteracao()
    {
        await _app.Get<ISettingsService>().UpdateAsync(
            settings => settings with { Theme = AppTheme.Dark, CustomSizes = [new CustomLabelSize(new SizeMm(45, 20), 2)] }, Token);

        using var second = new AppFixture(_app.BaseDirectory);
        await second.Get<StartupUseCase>().ExecuteAsync(Token);
        var restored = second.Get<ISettingsService>().Current;
        Assert.Equal(AppTheme.Dark, restored.Theme);
        Assert.Equal(new SizeMm(45, 20), Assert.Single(restored.CustomSizes).Size);
    }

    [Fact]
    public async Task Rascunho_sobrevive_ao_fechamento()
    {
        var template = (await _app.Get<ITemplateService>().GetAllAsync(Token))[0];
        var draft = new LabelDraft(template.ToDocument([new LabelContent { ProductName = "Camiseta" }]), template.Id);
        var store = _app.Get<IDraftStore>();
        await store.SaveAsync(draft, Token);

        var loaded = (await store.LoadAsync(Token))!;
        Assert.Equal(template.Id, loaded.TemplateId);
        Assert.Equal("Camiseta", Assert.Single(loaded.Document.Contents).ProductName);

        await store.ClearAsync(Token);
        Assert.Null(await store.LoadAsync(Token));
    }

    [Fact]
    public async Task Rascunho_corrompido_e_ignorado()
    {
        await File.WriteAllTextAsync(Path.Combine(_app.Location.DataDirectory, "rascunho.json"), "{\"Document\":", Token);
        Assert.Null(await _app.Get<IDraftStore>().LoadAsync(Token));
    }
}
