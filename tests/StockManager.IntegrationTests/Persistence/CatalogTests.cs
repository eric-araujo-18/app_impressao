using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Persistence;

/// <summary>Produtos, variações, códigos e categorias gravados de verdade.</summary>
public sealed class CatalogTests : StoreTest
{
    private static ProductFamily Grid(string name, params (string Size, string Color)[] variations) => new()
    {
        Name = name,
        Price = 100,
        Cost = 40,
        Variations = [.. variations.Select(variation => new Product { Size = variation.Size, Color = variation.Color })],
    };

    private async Task<IReadOnlyList<string>> SearchAsync(CatalogFilter filter) =>
        [.. (await Catalog.SearchAsync(filter, PageRequest.All, Token)).Items.Select(family => family.Name)];

    private async Task<string> RefusalAsync(ProductFamily family) =>
        (await Catalog.SaveAsync(family, cancellationToken: Token)).Issues.Select(issue => issue.Code).FirstOrDefault() ?? "gravado";

    [Fact]
    public async Task Codigos_sao_numerados_sem_repetir_nem_reaproveitar()
    {
        var first = await SaveAsync(Grid("Boné", ("", "")));
        Assert.Equal(("PRD-000001", "PRD-000001", "1000000001"), (first.Code, first.Variations[0].Code, first.Variations[0].Barcode));

        await Catalog.DeleteAsync([first.Id], Token);
        var typed = await SaveAsync(new ProductFamily { Name = "Cinto", Variations = [new Product { Code = "PRD-000002", Barcode = "1000000002" }] });
        var next = await SaveAsync(Grid("Meia", ("", "")));
        Assert.Equal("PRD-000002", typed.Code);
        Assert.Equal(("PRD-000003", "1000000003"), (next.Code, next.Variations[0].Barcode));
    }

    [Fact]
    public async Task Codigo_de_barras_gerado_nunca_tem_tamanho_de_codigo_oficial()
    {
        var saved = await SaveAsync(Grid("Camisa", ("P", ""), ("M", ""), ("G", "")));
        Assert.All(saved.Variations, variation => Assert.False(Gtin.HasGtinLength(variation.Barcode)));
        await ConfigureAsync(store => store with { GeneratesBarcodes = false });
        Assert.Equal(string.Empty, (await SaveAsync(Grid("Meia", ("", "")))).Variations[0].Barcode);
    }

    [Fact]
    public async Task Cada_variacao_tem_codigo_estoque_e_preco_proprios()
    {
        var family = Grid("Camisa polo", ("P", "Azul"), ("M", "Azul"), ("M", "Preta"));
        family.Variations[2].HasOwnPrice = true;
        family.Variations[2].Price = 120;
        var saved = await SaveAsync(family, new Dictionary<Guid, decimal> { [family.Variations[0].PublicId] = 3, [family.Variations[2].PublicId] = 5 });

        Assert.Equal(["PRD-000001-01", "PRD-000001-02", "PRD-000001-03"], saved.Variations.Select(variation => variation.Code));
        Assert.Equal([3m, 0m, 5m], saved.Variations.Select(variation => variation.Stock));
        Assert.Equal([100m, 100m, 120m], saved.Variations.Select(variation => variation.Price));
        Assert.Equal(8, saved.Stock);
        Assert.Equal("Camisa polo · M · Preta", (await Catalog.FindByCodeAsync(saved.Variations[2].Barcode, Token))!.FullName);

        saved.Variations.Add(new Product { Size = "G", Color = "Preta" });
        saved.Price = 110;
        saved = await SaveAsync(saved);
        Assert.Equal("PRD-000001-04", saved.Variations[3].Code);
        Assert.Equal([110m, 110m, 120m, 110m], saved.Variations.Select(variation => variation.Price));
        Assert.Equal([3m, 0m, 5m, 0m], saved.Variations.Select(variation => variation.Stock));
    }

    [Fact]
    public async Task Codigo_de_outro_produto_e_recusado_sem_diferenciar_maiusculas()
    {
        await SaveAsync(new ProductFamily { Name = "Boné", Variations = [new Product { Code = "BON-1", Barcode = "7891234567895" }] });
        Assert.Equal("product.code.duplicate", await RefusalAsync(new ProductFamily { Name = "Cinto", Variations = [new Product { Code = "bon-1" }] }));
        Assert.Equal("product.barcode.duplicate", await RefusalAsync(new ProductFamily { Name = "Cinto", Variations = [new Product { Barcode = "7891234567895" }] }));
        Assert.Equal("product.barcode.digit", await RefusalAsync(new ProductFamily { Name = "Cinto", Variations = [new Product { Barcode = "7891234567890" }] }));
        Assert.Equal(["Boné"], await SearchAsync(new CatalogFilter()));
    }

    [Fact]
    public async Task Trocar_os_codigos_de_duas_variacoes_entre_si_funciona()
    {
        var saved = await SaveAsync(Grid("Camisa", ("P", ""), ("M", "")));
        (saved.Variations[0].Code, saved.Variations[1].Code) = (saved.Variations[1].Code, saved.Variations[0].Code);
        (saved.Variations[0].Barcode, saved.Variations[1].Barcode) = (saved.Variations[1].Barcode, saved.Variations[0].Barcode);
        saved = await SaveAsync(saved);
        Assert.Equal(["PRD-000001-02", "PRD-000001-01"], saved.Variations.Select(variation => variation.Code));
        Assert.Equal(["1000000002", "1000000001"], saved.Variations.Select(variation => variation.Barcode));
    }

    [Fact]
    public async Task Gravar_um_produto_nunca_altera_o_saldo()
    {
        var product = await AddProductAsync("Boné", 50, stock: 7);
        var family = (await Catalog.FindAsync(product.FamilyId, Token))!;
        family.Variations[0].Stock = 999;
        family.Name = "Boné novo";
        Assert.Equal(7, (await SaveAsync(family, new Dictionary<Guid, decimal> { [product.PublicId] = 50 })).Stock);
        var movement = Assert.Single(await GetMovementsAsync(product));
        Assert.Equal((StockMovementKind.InitialStock, 7m, 7m), (movement.Kind, movement.Quantity, movement.Balance));
    }

    [Fact]
    public async Task Edicao_sobre_dados_antigos_e_recusada()
    {
        var first = await SaveAsync(Grid("Boné", ("", "")));
        var second = first.Clone();
        first.Name = "Boné azul";
        await SaveAsync(first);
        second.Name = "Boné verde";
        Assert.Equal("product.changed", await RefusalAsync(second));
        Assert.Equal(["Boné azul"], await SearchAsync(new CatalogFilter()));
    }

    [Fact]
    public async Task Variacao_sem_historico_pode_sair_e_com_historico_so_e_desativada()
    {
        var family = Grid("Camisa", ("P", ""), ("M", ""), ("G", ""));
        var saved = await SaveAsync(family, new Dictionary<Guid, decimal> { [family.Variations[0].PublicId] = 1 });
        var withHistory = saved.Variations[0];

        saved.Variations.RemoveAt(2);
        saved = await SaveAsync(saved);
        Assert.Equal(["P", "M"], saved.Variations.Select(variation => variation.Size));

        saved.Variations.RemoveAt(0);
        Assert.Equal("product.variations.history", await RefusalAsync(saved));
        saved = (await Catalog.FindAsync(saved.Id, Token))!;
        saved.Variations.Single(variation => variation.Id == withHistory.Id).IsActive = false;
        saved = await SaveAsync(saved);
        Assert.False(saved.Variations[0].IsAvailable);
    }

    [Fact]
    public async Task Excluir_apaga_o_que_nao_tem_historico_e_desativa_o_resto()
    {
        var used = await AddProductAsync("Boné", 50, stock: 1);
        var unused = await AddProductAsync("Cinto", 50, stock: 0);
        Assert.Equal(new CatalogRemoval(1, 1), await Catalog.DeleteAsync([used.FamilyId, unused.FamilyId], Token));
        Assert.Equal([], await SearchAsync(new CatalogFilter { IsActive = true }));
        Assert.Equal(["Boné"], await SearchAsync(new CatalogFilter { IsActive = false }));
        Assert.Equal(1, (await Catalog.FindAsync(used.FamilyId, Token))!.Stock);

        await Catalog.SetActiveAsync([used.FamilyId], isActive: true, Token);
        Assert.Equal(["Boné"], await SearchAsync(new CatalogFilter { IsActive = true }));
    }

    [Fact]
    public async Task Pesquisa_encontra_por_nome_codigo_barras_marca_tamanho_e_cor_sem_acentos()
    {
        var family = Grid("Calça jeans", ("42", "Índigo"));
        family.Brand = "Sertão";
        family.Variations[0].Barcode = "7891234567895";
        await SaveAsync(family);
        await SaveAsync(Grid("Boné", ("", "")));
        foreach (var text in new[] { "calca", "JEANS indigo", "prd-000001", "7891234567895", "sertao", "42" })
        {
            Assert.Equal(["Calça jeans"], await SearchAsync(new CatalogFilter { Text = text }));
        }

        Assert.Equal([], await SearchAsync(new CatalogFilter { Text = "calça vermelha" }));
    }

    [Fact]
    public async Task Filtros_por_situacao_do_estoque_olham_cada_variacao()
    {
        var family = Grid("Camisa", ("P", ""), ("M", ""), ("G", ""));
        family.MinimumStock = 2;
        await SaveAsync(family, new Dictionary<Guid, decimal> { [family.Variations[1].PublicId] = 2, [family.Variations[2].PublicId] = 9 });
        async Task<IReadOnlyList<string>> FindAsync(StockLevel level) =>
            [.. (await Catalog.SearchVariationsAsync(new CatalogFilter { Level = level }, PageRequest.All, Token)).Items.Select(product => product.Size)];
        Assert.Equal(["P"], await FindAsync(StockLevel.Out));
        Assert.Equal(["M"], await FindAsync(StockLevel.Low));
        Assert.Equal(["G"], await FindAsync(StockLevel.Normal));
        Assert.Equal(["Camisa"], await SearchAsync(new CatalogFilter { Level = StockLevel.Low }));
    }

    [Fact]
    public async Task Paginas_nao_repetem_nem_pulam_produtos()
    {
        for (var number = 0; number < 12; number++)
        {
            await SaveAsync(Grid($"Produto {number % 3}", ("", "")));
        }

        var pages = new List<PagedResult<ProductFamily>>();
        for (var index = 0; index < 3; index++)
        {
            pages.Add(await Catalog.SearchAsync(new CatalogFilter(), new PageRequest(index, 5), Token));
        }

        Assert.Equal([5, 5, 2], pages.Select(page => page.Items.Count));
        Assert.Equal(12, pages.SelectMany(page => page.Items).DistinctBy(family => family.Id).Count());
        Assert.All(pages, page => Assert.Equal(12, page.TotalCount));
    }

    [Fact]
    public async Task Foto_e_trocada_removida_e_apagada_com_o_produto()
    {
        var saved = (await Catalog.SaveAsync(Grid("Boné", ("", "")), picture: [1, 2, 3], cancellationToken: Token)).Value!;
        Assert.Equal([1, 2, 3], await Catalog.GetPictureAsync(saved.PictureId!.Value, Token));
        saved.Name = "Boné novo";
        saved = await SaveAsync(saved);
        Assert.NotNull(saved.PictureId);
        saved = (await Catalog.SaveAsync(saved, picture: [4], cancellationToken: Token)).Value!;
        Assert.Equal([4], await Catalog.GetPictureAsync(saved.PictureId!.Value, Token));
        saved = (await Catalog.SaveAsync(saved, picture: [], cancellationToken: Token)).Value!;
        Assert.Null(saved.PictureId);

        saved = (await Catalog.SaveAsync(saved, picture: [5], cancellationToken: Token)).Value!;
        await Catalog.DeleteAsync([saved.Id], Token);
        await using var context = await OpenDatabaseAsync();
        Assert.Equal(0, await context.Pictures.CountAsync(Token));
    }

    [Fact]
    public async Task Duplicar_copia_os_dados_com_codigos_novos_e_sem_estoque()
    {
        var family = Grid("Camisa", ("P", "Azul"), ("M", "Azul"));
        family.Supplier = "Malharia";
        var saved = await SaveAsync(family, new Dictionary<Guid, decimal> { [family.Variations[0].PublicId] = 4 });
        var copy = (await Catalog.DuplicateAsync(saved.Id, Token)).Value!;
        Assert.Equal(("Malharia", 0m, "PRD-000002"), (copy.Supplier, copy.Stock, copy.Code));
        Assert.Equal(["PRD-000002-01", "PRD-000002-02"], copy.Variations.Select(variation => variation.Code));
        Assert.Empty(copy.Variations.Select(variation => variation.Barcode).Intersect(saved.Variations.Select(variation => variation.Barcode)));
    }

    [Fact]
    public async Task Recusa_nao_deixa_nada_pela_metade()
    {
        await SaveAsync(new ProductFamily { Name = "Boné", Variations = [new Product { Code = "A" }] });
        var refused = Grid("Camisa", ("P", ""), ("M", ""));
        refused.Variations[1].Code = "A";
        Assert.Equal("product.code.duplicate", await RefusalAsync(refused));
        Assert.Equal(string.Empty, refused.Variations[0].Code);
        Assert.Equal("PRD-000001", (await SaveAsync(Grid("Cinto", ("", "")))).Code);
    }

    [Fact]
    public async Task Categorias_filtram_com_as_subcategorias_e_somam_o_estoque()
    {
        var service = App.Get<ICategoryService>();
        await service.AddSuggestedAsync(Token);
        await service.AddSuggestedAsync(Token);
        var categories = await service.GetAllAsync(Token);
        Assert.Equal(CategoryService.Suggested.Order(StringComparer.CurrentCultureIgnoreCase), categories.Select(category => category.Name));

        var shirts = categories.Single(category => category.Name == "Camisas");
        Assert.True((await service.SaveAsync(new Category { Name = "Polo", ParentId = shirts.Id }, Token)).Succeeded);
        var polo = (await service.GetAllAsync(Token)).Single(category => category.Name == "Polo");
        Assert.Equal("Camisas › Polo", polo.FullName);
        await AddProductAsync("Camisa polo", 100, 2, family => (family.CategoryId, family.Cost) = (polo.Id, 40));
        await AddProductAsync("Camisa lisa", 80, 1.5m, family => (family.CategoryId, family.Unit) = (shirts.Id, MeasureUnit.Meter));
        await AddProductAsync("Boné", 30, 1);

        Assert.Equal(["Camisa lisa", "Camisa polo"], await SearchAsync(new CatalogFilter { CategoryId = shirts.Id }));
        Assert.Equal(["Camisa polo"], await SearchAsync(new CatalogFilter { CategoryId = polo.Id }));
        Assert.Equal(["Boné"], await SearchAsync(new CatalogFilter { WithoutCategory = true }));
        var summaries = (await service.GetSummariesAsync(Token)).ToDictionary(summary => summary.CategoryId ?? 0);
        Assert.Equal(new CategorySummary(polo.Id, 1, 1, 2, 80, 200), summaries[polo.Id]);
        Assert.Equal(new CategorySummary(shirts.Id, 1, 1, 1.5m, 0, 120), summaries[shirts.Id]);
        Assert.Equal(new CategorySummary(null, 1, 1, 1, 0, 30), summaries[0]);
    }

    [Fact]
    public async Task Categoria_com_produtos_so_sai_depois_de_dar_destino_a_eles()
    {
        var service = App.Get<ICategoryService>();
        async Task<Category> AddAsync(string name, int? parent = null)
        {
            var category = new Category { Name = name, ParentId = parent };
            Assert.True((await service.SaveAsync(category, Token)).Succeeded);
            return category;
        }

        var shirts = await AddAsync("Camisas");
        var polo = await AddAsync("Polo", shirts.Id);
        var others = await AddAsync("Outros");
        await AddProductAsync("Camisa polo", 100, 1, family => family.CategoryId = polo.Id);

        Assert.Equal("category.delete.children", (await service.DeleteAsync(shirts.Id, null, Token)).Issues[0].Code);
        Assert.Equal("category.delete.target", (await service.DeleteAsync(polo.Id, polo.Id, Token)).Issues[0].Code);
        Assert.True((await service.DeleteAsync(polo.Id, others.Id, Token)).Succeeded);
        Assert.Equal(["Camisa polo"], await SearchAsync(new CatalogFilter { CategoryId = others.Id }));
        Assert.True((await service.DeleteAsync(others.Id, null, Token)).Succeeded);
        Assert.Equal(["Camisa polo"], await SearchAsync(new CatalogFilter { WithoutCategory = true }));
    }

    [Fact]
    public async Task Categoria_repetida_ou_em_tres_niveis_e_recusada()
    {
        var service = App.Get<ICategoryService>();
        var shirts = new Category { Name = "Camisas" };
        await service.SaveAsync(shirts, Token);
        var polo = new Category { Name = "Polo", ParentId = shirts.Id };
        await service.SaveAsync(polo, Token);
        async Task<string> RefuseAsync(Category category) => (await service.SaveAsync(category, Token)).Issues[0].Code;
        Assert.Equal("category.name.duplicate", await RefuseAsync(new Category { Name = " CAMISAS " }));
        Assert.Equal("category.name.duplicate", await RefuseAsync(new Category { Name = "pólo", ParentId = shirts.Id }));
        Assert.Equal("category.parent.level", await RefuseAsync(new Category { Name = "Piquê", ParentId = polo.Id }));
        Assert.Equal("category.name.required", await RefuseAsync(new Category()));
        Assert.True((await service.SaveAsync(new Category { Name = "Polo" }, Token)).Succeeded);
    }

    [Fact]
    public async Task Produto_criado_em_um_aplicativo_aparece_no_outro()
    {
        using var labels = await OpenCompanionAsync();
        var products = labels.Get<IProductService>();
        var family = Grid("Camisa", ("M", "Azul"), ("G", "Azul"));
        family.Brand = "Sol";
        var saved = await SaveAsync(family);
        var found = await products.SearchAsync("camisa", Token);
        Assert.Equal(["Camisa · G · Azul", "Camisa · M · Azul"], found.Select(product => product.FullName).Order());
        Assert.All(found, product => Assert.Equal("Sol", LabelContent.FromProduct(product).Brand));

        var edited = found.Single(product => product.Size == "M").Clone();
        edited.Price = 89.90m;
        Assert.True((await products.SaveAsync(edited, Token)).Succeeded);
        saved = (await Catalog.FindAsync(saved.Id, Token))!;
        Assert.Equal([89.90m, 100m], saved.Variations.Select(variation => variation.Price));
        Assert.Equal(40, saved.Cost);

        var created = (await products.SaveAsync(new Product { Name = "Cinto", Price = 50 }, Token)).Value!;
        Assert.Equal((string.Empty, string.Empty), (created.Code, created.Barcode));
        Assert.Equal(1, await Catalog.CountMissingCodesAsync(Token));
        Assert.Equal(1, await Catalog.GenerateMissingCodesAsync(Token));
        Assert.Equal("PRD-000002", (await Catalog.FindAsync(created.FamilyId, Token))!.Code);
    }

    [Fact]
    public async Task Produto_desativado_some_do_LabelStudio()
    {
        using var labels = await OpenCompanionAsync();
        var product = await AddProductAsync("Boné", 50);
        await Catalog.SetActiveAsync([product.FamilyId], isActive: false, Token);
        Assert.Empty(await labels.Get<IProductService>().SearchAsync(null, Token));
    }

    [Fact]
    public async Task Sugestoes_reunem_o_que_ja_foi_usado()
    {
        var family = Grid("Camisa", ("M", "Azul"), ("G", "azul"));
        (family.Brand, family.Supplier, family.Location) = ("Sol", "Malharia", "A1");
        await SaveAsync(family);
        var suggestions = await Catalog.GetSuggestionsAsync(Token);
        Assert.Equal(["Sol", "Malharia", "A1"], [.. suggestions.Brands, .. suggestions.Suppliers, .. suggestions.Locations]);
        Assert.Equal(["G", "M"], suggestions.Sizes);
        Assert.Single(suggestions.Colors);
    }
}
