using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Persistence;

/// <summary>Cadastro de fornecedores, a ligação com os produtos e as compras, a ficha de cada um e a planilha.</summary>
public sealed class SupplierTests : StoreTest
{
    private ISupplierService Suppliers => App.Get<ISupplierService>();

    private DateOnly Today => DateOnly.FromDateTime(Clock.GetLocalNow().DateTime);

    private async Task<Supplier> SaveSupplierAsync(Supplier supplier)
    {
        var result = await Suppliers.SaveAsync(supplier, Token);
        Assert.True(result.Succeeded, result.ErrorMessage);
        return result.Value!;
    }

    private async Task<List<string>> FindAsync(SupplierFilter filter) =>
        [.. (await Suppliers.SearchAsync(filter, PageRequest.All, Token)).Items.Select(item => item.Supplier.Name)];

    private Task<OperationResult> BuyAsync(Product product, decimal quantity, int supplierId, decimal? unitCost = null, string document = "") =>
        Stock.RegisterAsync(new StockEntry(product.Id, StockMovementKind.Purchase, quantity, string.Empty, Document: document, SupplierId: supplierId, UnitCost: unitCost), Token);

    [Fact]
    public async Task Fornecedor_so_com_o_nome_e_gravado_sem_repetir_nome_nem_documento()
    {
        var supplier = await SaveSupplierAsync(new Supplier { Name = " Calçados Sul ", Document = "11.222.333/0001-81", City = "Novo Hamburgo", State = "rs" });
        Assert.Equal(("Calçados Sul", "11222333000181", "RS", true), (supplier.Name, supplier.Document, supplier.State, supplier.IsActive));
        var simple = await SaveSupplierAsync(new Supplier { Name = "Malharia" });

        Assert.Equal("supplier.name.duplicate", (await Suppliers.SaveAsync(new Supplier { Name = "CALCADOS SUL" }, Token)).Issues[0].Code);
        Assert.Equal("supplier.document.duplicate", (await Suppliers.SaveAsync(new Supplier { Name = "Outra", Document = "11222333000181" }, Token)).Issues[0].Code);
        Assert.Equal("supplier.name.required", (await Suppliers.SaveAsync(new Supplier { Name = " " }, Token)).Issues[0].Code);

        // A pesquisa ignora acentos e aceita o CNPJ como ele é escrito.
        Assert.Equal(["Calçados Sul"], await FindAsync(new SupplierFilter { Text = "calcados" }));
        Assert.Equal(["Calçados Sul"], await FindAsync(new SupplierFilter { Text = "11.222.333/0001-81" }));
        Assert.Equal(["Calçados Sul"], await FindAsync(new SupplierFilter { Text = "hamburgo" }));
        Assert.Equal(["Calçados Sul", "Malharia"], await FindAsync(new SupplierFilter()));

        // Quem nunca foi usado sai do cadastro de vez.
        Assert.True((await Suppliers.RemoveAsync(simple.Id, Token)).Value);
        Assert.Null(await Suppliers.FindAsync(simple.Id, Token));
    }

    [Fact]
    public async Task Fornecedor_digitado_no_produto_vai_para_o_cadastro_e_acompanha_a_troca_de_nome()
    {
        var shoes = await AddProductAsync("Tênis", 200, change: family => family.Supplier = "Calçados Sul");
        var supplier = Assert.Single(await Suppliers.GetActiveAsync(Token));
        Assert.Equal("Calçados Sul", supplier.Name);

        // O mesmo nome escrito de outro jeito vai para o mesmo cadastro, com o nome dele.
        var sandals = await AddProductAsync("Sandália", 120, change: family => family.Supplier = "CALÇADOS SUL");
        Assert.Single(await Suppliers.GetActiveAsync(Token));
        var family = (await Catalog.FindAsync(sandals.FamilyId, Token))!;
        Assert.Equal((supplier.Id, "Calçados Sul"), (family.SupplierId!.Value, family.Supplier));

        // Mudar o nome no cadastro muda nos produtos.
        var renamed = supplier.Clone();
        renamed.Name = "Calçados do Sul";
        await SaveSupplierAsync(renamed);
        Assert.Equal("Calçados do Sul", (await Catalog.FindAsync(shoes.FamilyId, Token))!.Supplier);
        Assert.Equal(2, (await Suppliers.SearchAsync(new SupplierFilter(), PageRequest.All, Token)).Items[0].ProductCount);

        // Ligado a produtos, ele é desativado em vez de apagado.
        Assert.False((await Suppliers.RemoveAsync(supplier.Id, Token)).Value);
        Assert.False((await Suppliers.FindAsync(supplier.Id, Token))!.IsActive);
        Assert.Empty(await Suppliers.GetActiveAsync(Token));
        Assert.Empty(await FindAsync(new SupplierFilter()));
        Assert.Equal(["Calçados do Sul"], await FindAsync(new SupplierFilter { IsActive = false }));
    }

    [Fact]
    public async Task Compras_guardam_fornecedor_nota_e_custo_e_aparecem_na_ficha()
    {
        var supplier = await SaveSupplierAsync(new Supplier { Name = "Malharia Fio", LeadTimeDays = 10 });
        var shirt = await AddProductAsync("Camiseta", 50, stock: 0, family => family.Supplier = "Malharia Fio");
        var firstDay = Today;
        Assert.True((await BuyAsync(shirt, 10, supplier.Id, 21.5m, "4521")).Succeeded);
        Clock.Now = Clock.Now.AddDays(1);
        Assert.True((await BuyAsync(shirt, 5, supplier.Id)).Succeeded);

        // O fornecedor só vale para compras: a perda não fica no nome dele.
        Assert.True((await Stock.RegisterAsync(new StockEntry(shirt.Id, StockMovementKind.Loss, 1, string.Empty, SupplierId: supplier.Id), Token)).Succeeded);

        var file = (await Suppliers.GetFileAsync(supplier.Id, new DateRange(), Token))!;
        Assert.Equal([5m, 10m], file.Purchases.Select(movement => movement.Quantity));
        Assert.Equal((15m, 215m, "4521", 21.5m), (file.PurchasedQuantity, file.PurchasedAmount, file.Purchases[1].Document, file.Purchases[1].UnitCost!.Value));
        Assert.Equal(shirt.Id, Assert.Single(file.Products).Id);

        // O período da ficha separa as compras de cada dia.
        Assert.Equal([10m], (await Suppliers.GetFileAsync(supplier.Id, DateRange.Day(firstDay), Token))!.Purchases.Select(movement => movement.Quantity));
        Assert.Equal(["Malharia Fio"], await FindAsync(new SupplierFilter { PurchasedIn = DateRange.Day(firstDay) }));
        Assert.Empty(await FindAsync(new SupplierFilter { PurchasedIn = DateRange.Day(firstDay.AddDays(-1)) }));

        // As entradas e saídas filtram pelo fornecedor e mostram o nome dele.
        var movements = (await Stock.GetMovementsAsync(new MovementFilter { SupplierId = supplier.Id }, PageRequest.All, Token)).Items;
        Assert.Equal(2, movements.Count);
        Assert.All(movements, movement => Assert.Equal("Malharia Fio", movement.Supplier?.Name));
        var summary = Assert.Single((await Suppliers.SearchAsync(new SupplierFilter(), PageRequest.All, Token)).Items);
        Assert.Equal((1, Clock.Now.UtcDateTime), (summary.ProductCount, summary.LastPurchaseUtc!.Value));
    }

    [Fact]
    public async Task Fornecedores_e_compras_saem_em_planilha()
    {
        var supplier = await SaveSupplierAsync(new Supplier
        {
            Name = "Calçados Sul", Document = "11222333000181", Phone = "5133334444", City = "Novo Hamburgo", State = "RS", PaymentTerms = "30/60/90", LeadTimeDays = 15,
        });
        var shoes = await AddProductAsync("Tênis", 200, stock: 0, family => family.Supplier = supplier.Name);
        Assert.True((await BuyAsync(shoes, 6, supplier.Id, 95m, "889")).Succeeded);
        await App.Get<IPayableService>().AddAsync(new PayableDraft { SupplierId = supplier.Id, Amount = 570, FirstDueOn = Today.AddDays(-1) }, Token);

        var exports = App.Get<IExportService>();
        var suppliers = (await exports.ExportAsync(new ExportRequest(ExportKind.Suppliers), Token)).Value!;
        var table = CsvReader.Read(suppliers.Content).Value!;
        Assert.Equal(["Nome", "Razão social", "CNPJ ou CPF"], table.Headers.Take(3));
        var row = Assert.Single(table.Rows);
        string Cell(string header) => row[table.Headers.ToList().IndexOf(header)];
        Assert.Equal(
            ("Calçados Sul", "11.222.333/0001-81", "30/60/90", "15", "1", "570,00", "570,00", "Sim"),
            (Cell("Nome"), Cell("CNPJ ou CPF"), Cell("Condições de pagamento"), Cell("Prazo de entrega (dias)"), Cell("Produtos"), Cell("A pagar"), Cell("Vencido"), Cell("Ativo")));

        var purchases = (await exports.ExportAsync(
            new ExportRequest(ExportKind.Purchases) { Movements = new MovementFilter { SupplierId = supplier.Id, Period = DateRange.Day(Today) } }, Token)).Value!;
        var bought = Assert.Single(CsvReader.Read(purchases.Content).Value!.Rows);
        Assert.Equal(["Calçados Sul", "889", "Tênis", "6", "95,00", "570,00"], new[] { bought[1], bought[2], bought[4], bought[7], bought[8], bought[9] });
        Assert.StartsWith("Compras ", purchases.FileName, StringComparison.Ordinal);
    }
}
