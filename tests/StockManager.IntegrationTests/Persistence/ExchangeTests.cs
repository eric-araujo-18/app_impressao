using System.Text;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Persistence;

/// <summary>Importação e exportação de planilhas, gravadas em um banco de verdade.</summary>
public sealed class ExchangeTests : StoreTest
{
    private static readonly DateOnly Today = new(2026, 12, 14);

    private IImportService Imports => App.Get<IImportService>();

    private IExportService Exports => App.Get<IExportService>();

    [Fact]
    public async Task Produtos_exportados_voltam_pela_importacao_sem_mudar_nada()
    {
        var clothes = await AddCategoryAsync("Roupas");
        var shirts = await AddCategoryAsync("Camisetas", clothes.Id);
        var shirt = SampleShirt();
        shirt.CategoryId = shirts.Id;
        shirt.Variations[1].HasOwnPrice = true;
        shirt.Variations[1].Price = 64.90m;
        await SaveAsync(shirt, shirt.Variations.ToDictionary(variation => variation.PublicId, _ => 5m));
        await AddProductAsync("Cinto de couro", 129m, 4, family =>
        {
            family.Notes = "Couro legítimo\nNão molhar";
            family.WeightKg = 0.25m;
            family.PromotionStartsOn = Today;
        });

        var export = await Exports.ExportAsync(ExportKind.Products, new DateRange(), Token);

        Assert.True(export.Succeeded, export.ErrorMessage);
        Assert.Equal($"Produtos {Today:yyyy-MM-dd}.csv", export.Value!.FileName);
        Assert.Equal(5, export.Value.Rows);
        var request = Request(ImportKind.Products, export.Value.Content);
        Assert.Equal(ImportFields.Product.All.Count, request.Columns.Count);
        var preview = await PreviewAsync(request);
        Assert.All(preview.Rows, row => Assert.True(row.Action == ImportAction.Unchanged, Describe(preview)));
        Assert.False(preview.CanImport);
        Assert.Equal("import.nothing", (await Imports.ImportAsync(request, preview, Token)).Issues[0].Code);
    }

    [Fact]
    public async Task Importacao_inclui_produtos_com_grade_categorias_e_estoque_inicial()
    {
        var latin = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
        var request = Request(ImportKind.Products, latin.GetBytes(
            """
            Nome,Categoria,Marca,Unidade,Custo,Preço de venda,Tamanho,Cor,Código de barras,Estoque
            Camiseta básica,Roupas > Camisetas,Algodão Bom,Peça,"24,50","59,90",P,Preta,,10
            Camiseta básica,Roupas > Camisetas,Algodão Bom,Peça,"24,50","59,90",M,Preta,,8
            Cinto de couro,Acessórios,,un,61,"129,00",,,7891234567895,5
            """));

        var preview = await PreviewAsync(request);

        AssertActions(preview, ImportAction.Add, ImportAction.Add, ImportAction.Add);
        Assert.Equal("Produto novo, categoria nova \"Roupas › Camisetas\", preço R$ 59,90, estoque inicial 10 pç.", preview.Rows[0].Details);
        Assert.Equal("Variação nova, preço R$ 59,90, estoque inicial 8 pç.", preview.Rows[1].Details);
        Assert.Equal("Camiseta básica · M · Preta", preview.Rows[1].Item);
        Assert.Equal(new ImportSummary(3, 0, 0, 0), await ImportAsync(request, preview));

        var families = (await Catalog.SearchAsync(new CatalogFilter(), PageRequest.All, Token)).Items;
        var shirt = Assert.Single(families, family => family.Name == "Camiseta básica");
        Assert.Equal("Roupas › Camisetas", shirt.Category!.FullName);
        Assert.Equal(MeasureUnit.Piece, shirt.Unit);
        Assert.Equal([10m, 8m], shirt.Variations.Select(variation => variation.Stock));
        Assert.All(shirt.Variations, variation => Assert.StartsWith(shirt.Code + "-", variation.Code, StringComparison.Ordinal));
        var belt = Assert.Single(families, family => family.Name == "Cinto de couro");
        Assert.Equal("Acessórios", belt.Category!.FullName);
        Assert.Equal(MeasureUnit.Unit, belt.Unit);
        Assert.Equal("7891234567895", belt.Variations[0].Barcode);
        var movement = Assert.Single(await GetMovementsAsync(belt.Variations[0]));
        Assert.Equal((StockMovementKind.Import, MovementOrigin.Import, 5m), (movement.Kind, movement.Origin, movement.Quantity));
        Assert.Equal(3, (await App.Get<ICategoryRepository>().GetAllAsync(Token)).Count);
    }

    [Fact]
    public async Task Planilha_de_estoque_da_loja_traz_o_cadastro_e_deixa_de_fora_os_totais()
    {
        // O cabeçalho da planilha que a loja usava antes do StockManager. Item, os totais e a situação do mínimo são calculados por ela.
        var request = Request(ImportKind.Products, """
            Item;Código de Barras;Nome do Produto;Marca;Fornecedor;Estoque;Unidade de Medida;Valor Unit. Compra;Valor Unit. Varejo;Valor Unit. Atacado;Valor Total Compra;Valor Total Varejo;Valor Total Atacado;Qtde p/ Atacado;Estoque Mín.;Status Estoque Mín.;Outras Informações
            1;7891234567895;BLUSA LISTRADA;Sol;Malharia;3;PÇ;R$ 16,00;R$ 35,00;R$ 0,00;R$ 48,00;R$ 105,00;R$ 0,00;0;1;OK;Coleção de verão
            2;7891234567888;BERMUDA JEANS;Rio;Confecções Rio;10;PÇ;R$ 40,00;R$ 89,90;R$ 75,00;R$ 400,00;R$ 899,00;R$ 750,00;6;2;OK;
            """);

        Assert.Equal(
            ["1 barcode", "2 name", "3 brand", "4 supplier", "5 stock", "6 unit", "7 cost", "8 price", "9 wholesale", "13 wholesale-minimum", "14 minimum", "16 notes"],
            request.Columns.OrderBy(pair => pair.Value).Select(pair => $"{pair.Value} {pair.Key}"));
        var preview = await PreviewAsync(request);
        AssertActions(preview, ImportAction.Add, ImportAction.Add);
        await ImportAsync(request, preview);

        var families = (await Catalog.SearchAsync(new CatalogFilter(), PageRequest.All, Token)).Items;
        var blouse = Assert.Single(families, family => family.Name == "BLUSA LISTRADA");
        Assert.Equal<(string, string, MeasureUnit, decimal?, decimal?, decimal?, decimal, decimal, string)>(
            ("Sol", "Malharia", MeasureUnit.Piece, 16m, 35m, null, 0m, 1m, "Coleção de verão"),
            (blouse.Brand, blouse.Supplier, blouse.Unit, blouse.Cost, blouse.Price, blouse.WholesalePrice, blouse.WholesaleMinimum, blouse.MinimumStock, blouse.Notes));
        Assert.Equal(("7891234567895", 3m), (blouse.Variations[0].Barcode, blouse.Variations[0].Stock));
        var shorts = Assert.Single(families, family => family.Name == "BERMUDA JEANS");
        Assert.Equal<(decimal?, decimal, decimal)>((75m, 6m, 10m), (shorts.WholesalePrice, shorts.WholesaleMinimum, shorts.Stock));
    }

    [Fact]
    public async Task Atualiza_so_o_que_veio_preenchido_e_nao_muda_o_saldo()
    {
        var cap = await AddProductAsync("Boné aba reta", 35m, 6, family => family.Brand = "Sol");
        var request = Request(ImportKind.Products, $"Código da variação;Preço de venda;Marca;Estoque\n{cap.Code};39,90;;9\n");

        var preview = await PreviewAsync(request);

        var row = Assert.Single(preview.Rows);
        Assert.Equal(ImportAction.Update, row.Action);
        Assert.Equal("Preço de venda: R$ 35,00 → R$ 39,90", row.Details);
        Assert.Equal("import.product.stock", Assert.Single(row.Issues).Code);
        Assert.True(row.HasWarnings);
        await ImportAsync(request, preview);
        var saved = (await Catalog.FindAsync(cap.FamilyId, Token))!;
        Assert.Equal((39.90m, "Sol", 6m), (saved.Price, saved.Brand, saved.Variations[0].Stock));
    }

    [Fact]
    public async Task Sem_grade_o_codigo_do_produto_e_o_da_unica_variacao()
    {
        var request = Request(ImportKind.Products, """
            Código do produto;Código da variação;Nome;Preço de venda
            CAM-01;;Camisa lisa;50
            CAM-02;CAM-02;Camisa listrada;55
            CAM-03;CAM-04;Camisa xadrez;60
            """);

        var preview = await PreviewAsync(request);

        AssertActions(preview, ImportAction.Add, ImportAction.Add, ImportAction.Error);
        Assert.Equal("import.product.codes", preview.Rows[2].Issues[0].Code);
        request = request with { Table = request.Table with { Rows = [.. request.Table.Rows.Take(2)] } };
        await ImportAsync(request, await PreviewAsync(request));
        var families = (await Catalog.SearchAsync(new CatalogFilter(), PageRequest.All, Token)).Items.OrderBy(family => family.Code, StringComparer.Ordinal).ToList();
        Assert.Equal(["CAM-01", "CAM-02"], families.Select(family => family.Code));
        Assert.Equal(["CAM-01", "CAM-02"], families.Select(family => family.Variations[0].Code));

        // Trocar o código de um produto sem grade pela coluna do produto troca o da variação, e a prévia mostra.
        var rename = Request(ImportKind.Products, $"Identificador;Código do produto\n{families[0].Variations[0].PublicId};CAM-10\n");
        preview = await PreviewAsync(rename);
        Assert.Equal("Código: CAM-01 → CAM-10", Assert.Single(preview.Rows).Details);
        await ImportAsync(rename, preview);
        Assert.Equal("CAM-10", (await Catalog.FindAsync(families[0].Id, Token))!.Code);
    }

    [Fact]
    public async Task Modos_so_incluir_novos_e_so_atualizar()
    {
        var cap = await AddProductAsync("Boné aba reta", 35m);
        var csv = $"Código da variação;Nome;Preço de venda\n{cap.Code};Boné aba reta;45\n;Meia cano alto;12\n";

        var addOnly = Request(ImportKind.Products, csv, ImportMode.AddOnly);
        var preview = await PreviewAsync(addOnly);
        AssertActions(preview, ImportAction.Skip, ImportAction.Add);
        await ImportAsync(addOnly, preview);
        Assert.Equal(35m, (await Catalog.FindAsync(cap.FamilyId, Token))!.Price);

        var updateOnly = Request(ImportKind.Products, csv.Replace("Meia cano alto", "Meia soquete", StringComparison.Ordinal), ImportMode.UpdateOnly);
        preview = await PreviewAsync(updateOnly);
        AssertActions(preview, ImportAction.Update, ImportAction.Skip);
        await ImportAsync(updateOnly, preview);
        Assert.Equal(45m, (await Catalog.FindAsync(cap.FamilyId, Token))!.Price);
        var names = (await Catalog.SearchAsync(new CatalogFilter(), PageRequest.All, Token)).Items.Select(family => family.Name);
        Assert.Equal(["Boné aba reta", "Meia cano alto"], names.Order());
    }

    [Fact]
    public async Task Erros_por_linha_impedem_a_importacao_e_nada_e_gravado()
    {
        var request = Request(ImportKind.Products, """
            Nome;Preço de venda;Tamanho;Código de barras;Estoque
            Camisa;abc;P;;1
            Camisa;10;P;;1
            Saia;20;;7,89123E+12;1
            Short;-5;;;1
            Bermuda;30;;;2
            """);

        var preview = await PreviewAsync(request);

        Assert.Equal((4, 1), (preview.Errors, preview.Added));
        Assert.False(preview.CanImport);
        Assert.Contains(preview.Rows[0].Issues, issue => issue.Message == "\"Preço de venda\" deveria ser um número, como 59,90, mas está \"abc\".");
        Assert.Contains(preview.Rows[1].Issues, issue => issue.Message == "Repete a variação da linha 2.");
        Assert.Contains(preview.Rows[2].Issues, issue => issue.Code == "import.value.scientific");
        Assert.Contains(preview.Rows[3].Issues, issue => issue.Code == "product.price.negative");
        Assert.Equal("import.errors", (await Imports.ImportAsync(request, preview, Token)).Issues[0].Code);
        Assert.Empty((await Catalog.SearchAsync(new CatalogFilter(), PageRequest.All, Token)).Items);
    }

    [Fact]
    public async Task Mudancas_feitas_depois_da_previa_nao_sao_sobrescritas()
    {
        var belt = await AddProductAsync("Cinto de couro", 10m, change: family => family.Variations[0].Code = "CINTO-1");
        var request = Request(ImportKind.Products, "Código do produto;Nome;Preço de venda\n;Carteira;50\nCINTO-1;;12\n");
        var preview = await PreviewAsync(request);
        AssertActions(preview, ImportAction.Add, ImportAction.Update);

        // Uma mudança que a prévia não mostra continua lá: a importação só troca o preço.
        var family = (await Catalog.FindAsync(belt.FamilyId, Token))!;
        family.Notes = "Alterado no LabelStudio";
        await SaveAsync(family);
        await ImportAsync(request, preview);
        var saved = (await Catalog.FindAsync(belt.FamilyId, Token))!;
        Assert.Equal((12m, "Alterado no LabelStudio"), (saved.Price, saved.Notes));

        // Uma mudança que altera a prévia pede para conferir de novo, e nada é gravado.
        request = Request(ImportKind.Products, "Código do produto;Nome;Preço de venda\n;Bolsa;80\nCINTO-1;;15\n");
        preview = await PreviewAsync(request);
        saved.Price = 13m;
        await SaveAsync(saved);
        Assert.Equal("import.changed", (await Imports.ImportAsync(request, preview, Token)).Issues[0].Code);
        Assert.Empty((await Catalog.SearchAsync(new CatalogFilter { Text = "Bolsa" }, PageRequest.All, Token)).Items);
        Assert.Equal(13m, (await Catalog.FindAsync(belt.FamilyId, Token))!.Price);
    }

    [Fact]
    public async Task Um_problema_na_gravacao_desfaz_todo_o_lote()
    {
        var belt = await AddProductAsync("Cinto de couro", 10m);
        var stale = (await Catalog.FindAsync(belt.FamilyId, Token))!;
        var current = (await Catalog.FindAsync(belt.FamilyId, Token))!;
        current.Notes = "Alterado no LabelStudio";
        await SaveAsync(current);
        stale.Price = 12m;
        var now = Clock.GetUtcNow().UtcDateTime;
        var batch = new ImportBatch
        {
            Categories = [new CategoryImport("/bolsas", new Category { Name = "Bolsas", CreatedAtUtc = now, UpdatedAtUtc = now })],
            Families =
            [
                new FamilyImport(new CatalogSave(new ProductFamily { Name = "Carteira", Price = 50m, Variations = [new Product()] }) { SavedAtUtc = now }, "/bolsas"),
                new FamilyImport(new CatalogSave(stale) { SavedAtUtc = now }, null),
            ],
        };

        var issues = await App.Get<IImportRepository>().SaveAsync(batch, Token);

        Assert.Equal("product.changed", Assert.Single(issues).Code);
        Assert.StartsWith("Cinto de couro: ", issues[0].Message, StringComparison.Ordinal);
        Assert.Equal(["Cinto de couro"], (await Catalog.SearchAsync(new CatalogFilter(), PageRequest.All, Token)).Items.Select(family => family.Name));
        Assert.Empty(await App.Get<ICategoryRepository>().GetAllAsync(Token));
        var kept = (await Catalog.FindAsync(belt.FamilyId, Token))!;
        Assert.Equal((10m, "Alterado no LabelStudio"), (kept.Price, kept.Notes));
    }

    [Fact]
    public async Task Clientes_reconhecidos_pelo_documento_com_os_zeros_que_o_excel_apaga()
    {
        var ana = await Customers.SaveAsync(new Customer { Name = "Ana Souza", Document = "012.345.678-90", Phone = "8534567890" }, Token);
        Assert.True(ana.Succeeded, ana.ErrorMessage);
        var request = Request(ImportKind.Customers, """
            Nome;CPF/CNPJ;Telefone;Cidade;CEP
            ;1234567890;(85) 99876-5432;Fortaleza;6010000
            Loja Exemplo Ltda;11.222.333/0001-81;;;
            """);

        var preview = await PreviewAsync(request);

        AssertActions(preview, ImportAction.Update, ImportAction.Add);
        Assert.Equal("Telefone: (85) 3456-7890 → (85) 99876-5432; CEP: (vazio) → 06010-000; Cidade: (vazio) → Fortaleza", preview.Rows[0].Details);
        Assert.Equal(["import.customer.zeros", "import.customer.zeros"], preview.Rows[0].Issues.Select(issue => issue.Code));
        Assert.Equal("Cliente novo, CNPJ 11.222.333/0001-81.", preview.Rows[1].Details);
        await ImportAsync(request, preview);
        var all = (await Customers.SearchAsync(null, PageRequest.All, Token)).Items;
        Assert.Equal(2, all.Count);
        var updated = all.Single(customer => customer.Id == ana.Value!.Id);
        Assert.Equal(("Ana Souza", "01234567890", "85998765432", "06010000"), (updated.Name, updated.Document, updated.Phone, updated.PostalCode));
        Assert.Equal(CustomerKind.Company, all.Single(customer => customer.Document == "11222333000181").Kind);

        var invalid = await PreviewAsync(Request(ImportKind.Customers, "Nome;E-mail\nBia;bia@\nAna Souza;ana@example.com\nAna Souza;ana2@example.com\n"));
        AssertActions(invalid, ImportAction.Error, ImportAction.Update, ImportAction.Error);
        Assert.Equal("customer.email.format", invalid.Rows[0].Issues[0].Code);
        Assert.Equal("Repete o cliente da linha 3.", invalid.Rows[2].Issues[0].Message);
    }

    [Fact]
    public async Task Categorias_criadas_com_a_principal_e_situacao_atualizada()
    {
        var clothes = await AddCategoryAsync("Roupas");
        var request = Request(ImportKind.Categories, """
            Categoria;Categoria principal;Ativa
            Camisetas;Roupas;Sim
            Roupas;;Não
            Bermudas;Moda praia;Sim
            Camisetas;roupas;Sim
            """);

        var preview = await PreviewAsync(request);

        AssertActions(preview, ImportAction.Add, ImportAction.Update, ImportAction.Add, ImportAction.Error);
        Assert.Equal("Ativa: Sim → Não", preview.Rows[1].Details);
        Assert.Equal("Categoria nova, com a principal também nova.", preview.Rows[2].Details);
        Assert.Equal("Repete a categoria da linha 2.", preview.Rows[3].Issues[0].Message);

        request = request with { Table = request.Table with { Rows = [.. request.Table.Rows.Take(3)] } };
        await ImportAsync(request, await PreviewAsync(request));
        var categories = await App.Get<ICategoryRepository>().GetAllAsync(Token);
        Assert.Equal(["Moda praia", "Moda praia › Bermudas", "Roupas", "Roupas › Camisetas"], categories.Select(category => category.FullName));
        Assert.False(categories.Single(category => category.Id == clothes.Id).IsActive);
    }

    [Fact]
    public async Task Funcionario_precisa_de_permissao_e_nao_ve_custos()
    {
        await CreateAccountsAsync();
        var request = Request(ImportKind.Products, "Nome;Custo\nMeia;5\n");
        Assert.Equal(AccessControl.DeniedCode, (await Exports.ExportAsync(ExportKind.Products, new DateRange(), Token)).Issues[0].Code);
        Assert.Equal(AccessControl.DeniedCode, (await Imports.PreviewAsync(request, Token)).Issues[0].Code);

        await ConfigureAsync(store => store with { EmployeePermissions = [.. AccessRules.EmployeeDefaults, AccessRight.ExchangeData] });
        Assert.Equal(AccessControl.DeniedCode, (await Imports.PreviewAsync(request, Token)).Issues[0].Code);
        var customers = Request(ImportKind.Customers, "Nome\nBia\n");
        Assert.True((await Imports.PreviewAsync(customers, Token)).Succeeded);
        Assert.DoesNotContain(Imports.GetFields(ImportKind.Products), field => field.IsCost);
        Assert.False(Imports.SuggestColumns(ImportKind.Products, request.Table).ContainsKey(ImportFields.Product.Cost));
        var export = await Exports.ExportAsync(ExportKind.Products, new DateRange(), Token);
        Assert.DoesNotContain("Custo", Encoding.UTF8.GetString(export.Value!.Content), StringComparison.Ordinal);
        var template = Imports.Read(Imports.GetTemplate(ImportKind.Products).Content, ImportKind.Products).Value!;
        Assert.DoesNotContain(template.Headers, header => header.Contains("Custo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Modelos_trazem_os_cabecalhos_e_exemplos_que_a_importacao_aceita()
    {
        foreach (var kind in new[] { ImportKind.Products, ImportKind.Categories, ImportKind.Customers })
        {
            var template = Imports.GetTemplate(kind);
            var request = Request(kind, template.Content);
            Assert.Equal(Imports.GetFields(kind).Count, request.Columns.Count);
            var preview = await PreviewAsync(request);
            Assert.True(preview.CanImport, Describe(preview));
            Assert.All(preview.Rows, row => Assert.Equal(ImportAction.Add, row.Action));
        }
    }

    [Fact]
    public async Task Vendas_itens_pagamentos_e_movimentacoes_do_periodo()
    {
        var polo = await AddProductAsync("Camisa polo", 80m, 5, family => family.Cost = 30m);
        var sale = await SellAsync(CreateDraft((polo, 2)));
        var day = DateRange.Day(Today);

        Assert.Equal(
            [$"{sale.NumberText};14/12/2026 12:00;Consumidor não identificado;Concluída;Pago;2;160,00;0,00;0,00;0,00;160,00;0,00;0,00;160,00;0,00"],
            await ExportRowsAsync(ExportKind.Sales, day, row => string.Join(';', row.Cells.Take(15))));
        Assert.Equal(
            [$"{sale.NumberText};{polo.Code};Camisa polo;2;80,00;160,00;30,00;60,00"],
            await ExportRowsAsync(ExportKind.SaleItems, day, row => string.Join(';', row[0], row[3], row[4], row[8], row[10], row[13], row[14], row[15])));
        Assert.Equal([$"{sale.NumberText};Dinheiro;160,00;160,00"], await ExportRowsAsync(ExportKind.Payments, day, row => string.Join(';', row[0], row[4], row[5], row[6])));
        Assert.Equal(["Estoque inicial;5;5", "Venda;-2;3"], await ExportRowsAsync(ExportKind.Movements, day, row => string.Join(';', row[5], row[7], row[8])));
        Assert.Equal([$"{polo.Code};3;Normal;30,00;90,00;80,00;240,00;Sim"], await ExportRowsAsync(
            ExportKind.Stock, new DateRange(), row => string.Join(';', row[0], row[6], row[8], row[9], row[10], row[11], row[12], row[13])));
        Assert.Empty(await ExportRowsAsync(ExportKind.Sales, DateRange.Day(Today.AddDays(-1)), row => row[0]));

        Assert.True((await Stock.RegisterAsync(new StockEntry(polo.Id, StockMovementKind.Purchase, 4, "Compra de fornecedor", Document: "4521"), Token)).Succeeded);
        Assert.Equal(["Estoque inicial;5;", "Venda;-2;", "Entrada;4;4521"], await ExportRowsAsync(
            ExportKind.Movements, day, row => string.Join(';', row[5], row[7], row[10])));

        var file = (await Exports.ExportAsync(ExportKind.Sales, day, Token)).Value!;
        Assert.Equal("Vendas 2026-12-14 a 2026-12-14.csv", file.FileName);
        Assert.StartsWith("﻿Venda;Data;Cliente;", Encoding.UTF8.GetString(file.Content), StringComparison.Ordinal);
    }

    private static ProductFamily SampleShirt() => new()
    {
        Name = "Camiseta básica",
        Brand = "Algodão Bom",
        Unit = MeasureUnit.Piece,
        Price = 59.90m,
        Cost = 24.50m,
        PromotionalPrice = 49.90m,
        MinimumStock = 3,
        Variations =
        [
            new() { Size = "P", Color = "Preta" },
            new() { Size = "P", Color = "Branca" },
            new() { Size = "M", Color = "Preta" },
            new() { Size = "M", Color = "Branca" },
        ],
    };

    private static void AssertActions(ImportPreview preview, params ImportAction[] expected) =>
        Assert.True(preview.Rows.Select(row => row.Action).SequenceEqual(expected), Describe(preview));

    private static string Describe(ImportPreview preview) =>
        string.Join(Environment.NewLine, preview.Rows.Select(row => $"{row.Line} {row.Action} {row.Item}: {row.Details} {string.Join(" | ", row.Issues)}"));

    private static CsvTable Table(byte[] content)
    {
        var result = CsvReader.Read(content);
        Assert.True(result.Succeeded, result.ErrorMessage);
        return result.Value!;
    }

    private ImportRequest Request(ImportKind kind, string csv, ImportMode mode = ImportMode.AddAndUpdate) =>
        Request(kind, Encoding.UTF8.GetBytes(csv), mode);

    private ImportRequest Request(ImportKind kind, byte[] content, ImportMode mode = ImportMode.AddAndUpdate)
    {
        var read = Imports.Read(content, kind);
        Assert.True(read.Succeeded, read.ErrorMessage);
        return new ImportRequest(kind, read.Value!, Imports.SuggestColumns(kind, read.Value!), mode);
    }

    private async Task<ImportPreview> PreviewAsync(ImportRequest request)
    {
        var result = await Imports.PreviewAsync(request, Token);
        Assert.True(result.Succeeded, result.ErrorMessage);
        return result.Value!;
    }

    private async Task<ImportSummary> ImportAsync(ImportRequest request, ImportPreview preview)
    {
        var result = await Imports.ImportAsync(request, preview, Token);
        Assert.True(result.Succeeded, result.ErrorMessage + Environment.NewLine + Describe(preview));
        return result.Value!;
    }

    private async Task<Category> AddCategoryAsync(string name, int? parentId = null)
    {
        var category = new Category { Name = name, ParentId = parentId };
        var result = await App.Get<ICategoryService>().SaveAsync(category, Token);
        Assert.True(result.Succeeded, result.ErrorMessage);
        return category;
    }

    private async Task<List<string>> ExportRowsAsync(ExportKind kind, DateRange period, Func<CsvRow, string> select)
    {
        var result = await Exports.ExportAsync(kind, period, Token);
        Assert.True(result.Succeeded, result.ErrorMessage);
        return result.Value!.Rows == 0 ? [] : [.. Table(result.Value.Content).Rows.Select(select)];
    }
}
