using System.Collections.Concurrent;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Persistence;

/// <summary>Vendas, pagamentos, devoluções e cancelamentos gravados junto com o estoque.</summary>
public sealed class SaleTests : StoreTest
{
    private async Task<string> RefusalAsync(SaleDraft draft) =>
        (await Sales.RegisterAsync(draft, Token)).Issues.Select(issue => issue.Code).FirstOrDefault() ?? "gravada";

    [Fact]
    public async Task Venda_numera_baixa_o_estoque_e_guarda_os_dados_do_momento()
    {
        var family = new ProductFamily
        {
            Name = "Camisa polo",
            Price = 100,
            Cost = 40,
            Variations = [new Product { Size = "M", Color = "Azul" }, new Product { Size = "G", Color = "Azul" }],
        };
        family = await SaveAsync(family, family.Variations.ToDictionary(variation => variation.PublicId, _ => 5m));
        var belt = await AddProductAsync("Cinto", 49.90m, stock: 3);
        var sale = await SellAsync(CreateDraft((family.Variations[0], 2), (family.Variations[1], 1), (belt, 1)));

        Assert.Equal((1L, "000001", 349.90m), (sale.Number, sale.NumberText, sale.Total));
        Assert.Equal((SaleStatus.Completed, PaymentStatus.Paid), (sale.Status, sale.PaymentStatus));
        Assert.Equal(["Camisa polo · M · Azul", "Camisa polo · G · Azul", "Cinto"], sale.Items.Select(item => item.Description));
        Assert.Equal([40m, 40m, null], sale.Items.Select(item => item.UnitCost));
        Assert.Equal(Sale.UnidentifiedCustomer, sale.CustomerName);
        Assert.Equal(3, await GetStockAsync(family.Variations[0]));
        Assert.Equal(4, await GetStockAsync(family.Variations[1]));
        Assert.Equal(2, await GetStockAsync(belt));
        var movement = (await GetMovementsAsync(belt))[^1];
        Assert.Equal((StockMovementKind.Sale, -1m, 2m), (movement.Kind, movement.Quantity, movement.Balance));
        Assert.Equal((sale.Id, "Venda 000001"), (movement.SaleId, movement.Reason));

        family = (await Catalog.FindAsync(family.Id, Token))!;
        (family.Name, family.Price, family.Cost) = ("Camisa nova", 500, 300);
        await SaveAsync(family);
        sale = (await Sales.FindAsync(sale.Id, Token))!;
        Assert.Equal(("Camisa polo", 100m, 40m), (sale.Items[0].ProductName, sale.Items[0].UnitPrice, sale.Items[0].UnitCost));
        Assert.Equal(2, (await SellAsync(CreateDraft((belt, 1)))).Number);
    }

    [Fact]
    public async Task Pagamento_dividido_fica_pendente_ate_o_operador_informar_o_recebimento()
    {
        var product = await AddProductAsync("Jaqueta", 300);
        var draft = CreateDraft((product, 1)) with
        {
            Payments =
            [
                Paid(PaymentMethod.Pix, 100),
                new SalePayment { Method = PaymentMethod.CreditCard, Amount = 150, ReceivedAmount = 150, Installments = 3, Notes = "Aprovado na maquininha" },
                new SalePayment { Method = PaymentMethod.BankSlip, Amount = 50, DueDate = new DateOnly(2026, 12, 30), Reference = "23790.12345 60000.123456" },
            ],
        };
        var sale = await SellAsync(draft);
        Assert.Equal((PaymentStatus.PartiallyPaid, 250m, 50m), (sale.PaymentStatus, sale.NetReceived, sale.Outstanding));
        Assert.Equal([null, 3, null], sale.Payments.Select(payment => payment.Installments));
        Assert.Equal((new DateOnly(2026, 12, 30), "23790.12345 60000.123456"), (sale.Payments[2].DueDate, sale.Payments[2].Reference));

        // O boleto vai para Contas a receber; o Pix e o cartão já foram recebidos.
        var receivables = App.Get<IReceivableService>();
        var slip = Assert.Single((await receivables.SearchAsync(new ReceivableFilter { SaleId = sale.Id }, Token)).Items);
        Assert.Equal((sale.Payments[2].Id, 50m, new DateOnly(2026, 12, 30), ReceivableStatus.OnTime), (slip.Payment.Id, slip.Open, slip.DueDate, slip.Status));
        var today = new DateOnly(2026, 12, 14);
        var tooMuch = new ReceiptDraft { Lines = [new ReceiptLine(sale.Id, slip.Payment.Id, 51)], ReceivedOn = today, Method = PaymentMethod.Pix };
        Assert.Equal("receipt.range", (await receivables.ReceiveAsync(tooMuch, Token)).Issues[0].Code);
        var received = await receivables.ReceiveAsync(tooMuch with { Lines = [new ReceiptLine(sale.Id, slip.Payment.Id, 50)] }, Token);
        Assert.True(received.Succeeded, received.ErrorMessage);
        sale = (await Sales.FindAsync(sale.Id, Token))!;
        Assert.Equal((PaymentStatus.Paid, 0m), (sale.PaymentStatus, sale.Outstanding));
        Assert.Equal(9, await GetStockAsync(product));
    }

    [Fact]
    public async Task Venda_impossivel_e_recusada_sem_deixar_rastro()
    {
        var product = await AddProductAsync("Boné", 50, stock: 2);
        var other = await AddProductAsync("Cinto", 50, stock: 5);
        Assert.Equal("stock.shortage", await RefusalAsync(CreateDraft((other, 1), (product, 3))));
        Assert.Equal("payment.total.mismatch", await RefusalAsync(CreateDraft((product, 1)) with { Payments = [Paid(PaymentMethod.Pix, 49.99m)] }));
        Assert.Equal("sale.items.required", await RefusalAsync(new SaleDraft()));
        Assert.Equal("sale.quantity.zero", await RefusalAsync(CreateDraft((product, 0)) with { Payments = [] }));
        Assert.Equal("sale.quantity.fraction", await RefusalAsync(CreateDraft((product, 0.5m))));
        Assert.Equal("payment.card.forbidden", await RefusalAsync(CreateDraft((product, 1)) with { Notes = "4111 1111 1111 1111" }));

        await ConfigureAsync(store => store with { PaymentMethods = [PaymentMethod.Pix] });
        Assert.Equal("payment.method.disabled", await RefusalAsync(CreateDraft((product, 1))));
        await ConfigureAsync(store => store with { PaymentMethods = Enum.GetValues<PaymentMethod>() });

        await Catalog.SetActiveAsync([product.FamilyId], isActive: false, Token);
        Assert.Equal("sale.product.inactive", await RefusalAsync(CreateDraft((product, 1))));
        Assert.Equal((2m, 5m), (await GetStockAsync(product), await GetStockAsync(other)));
        Assert.Equal(0, (await Sales.SearchAsync(new SaleFilter(), PageRequest.All, Token)).TotalCount);

        // Nenhum número foi gasto com as recusas.
        Assert.Equal(1, (await SellAsync(CreateDraft((other, 1)))).Number);
    }

    [Fact]
    public async Task Mesmo_produto_em_dois_itens_soma_para_conferir_o_estoque()
    {
        var product = await AddProductAsync("Boné", 50, stock: 3);
        Assert.Equal("stock.shortage", await RefusalAsync(CreateDraft((product, 2), (product, 2))));
        await SellAsync(CreateDraft((product, 2), (product, 1)));
        Assert.Equal([3m, -2m, -1m], (await GetMovementsAsync(product)).Select(movement => movement.Quantity));
        Assert.Equal(0, await GetStockAsync(product));
    }

    [Fact]
    public async Task Loja_que_vende_sem_estoque_fica_com_saldo_negativo()
    {
        var product = await AddProductAsync("Boné", 50, stock: 1);
        await ConfigureAsync(store => store with { AllowsNegativeStock = true });
        await SellAsync(CreateDraft((product, 3)));
        Assert.Equal(-2, await GetStockAsync(product));
    }

    [Fact]
    public async Task Concluir_duas_vezes_grava_uma_venda_so()
    {
        var product = await AddProductAsync("Boné", 50);
        var draft = CreateDraft((product, 1));
        var sales = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SellAsync(draft)));
        Assert.Single(sales.DistinctBy(sale => sale.Id));
        Assert.Equal(9, await GetStockAsync(product));
    }

    [Fact]
    public async Task Preco_que_mudou_no_meio_do_caminho_pede_conferencia()
    {
        var product = await AddProductAsync("Boné", 50);
        var draft = CreateDraft((product, 1));
        var family = (await Catalog.FindAsync(product.FamilyId, Token))!;
        family.Price = 60;
        await SaveAsync(family);
        var refused = await Sales.RegisterAsync(draft, Token);
        Assert.Equal("sale.total.changed", refused.Issues[0].Code);
        Assert.Contains("R$ 60,00", refused.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Promocao_vale_so_nos_dias_marcados()
    {
        var today = new DateOnly(2026, 12, 14);
        var product = await AddProductAsync("Boné", 50, change: family =>
        {
            family.PromotionalPrice = 40;
            family.PromotionStartsOn = family.PromotionEndsOn = today;
        });
        var sale = await SellAsync(CreateDraft((product, 2)) with { ExpectedTotal = 80, Payments = [Paid(PaymentMethod.Pix, 80)] });
        Assert.Equal((100m, 20m, 80m), (sale.Subtotal, sale.PromotionDiscount, sale.Total));
        Assert.Equal((50m, 40m), (sale.Items[0].ListPrice, sale.Items[0].UnitPrice));
        Clock.Now = Clock.Now.AddDays(1);
        Assert.Equal(100, (await SellAsync(CreateDraft((product, 2)))).Total);
    }

    [Fact]
    public async Task Desconto_acima_do_limite_so_com_autorizacao_de_quem_pode()
    {
        var product = await AddProductAsync("Boné", 100);
        SaleDraft Discounted(decimal percent) => CreateDraft((product, 1)) with
        {
            Discount = Discount.Percent(percent),
            ExpectedTotal = 100 - percent,
            Payments = [Paid(PaymentMethod.Cash, 100 - percent)],
        };

        var sale = await SellAsync(Discounted(10));
        Assert.Equal((10m, 90m, string.Empty), (sale.SaleDiscount, sale.Total, sale.DiscountAuthorizedBy));
        // Sem usuários cadastrados não há quem autorize: o limite vale para todos.
        Assert.Equal(SaleCalculator.LimitIssue, await RefusalAsync(Discounted(11)));

        var (admin, _) = await CreateAccountsAsync();
        Assert.Equal(SaleCalculator.LimitIssue, await RefusalAsync(Discounted(11)));
        using (Access.Authorize(admin))
        {
            sale = await SellAsync(Discounted(11));
        }

        Assert.Equal(("Carla", "Davi, autorizado por Carla"), (sale.DiscountAuthorizedBy, sale.RegisteredBy));
        Assert.Equal(SaleCalculator.LimitIssue, await RefusalAsync(Discounted(11)));

        Assert.True((await Users.SignInAsync("carla", AdminPassword, Token)).Succeeded);
        sale = await SellAsync(Discounted(12));
        Assert.Equal(("Carla", "Carla"), (sale.DiscountAuthorizedBy, sale.RegisteredBy));
    }

    [Fact]
    public async Task Devolucao_parcial_e_cancelamento_voltam_ao_estoque_sem_apagar_nada()
    {
        var product = await AddProductAsync("Boné", 50, stock: 10);
        var sale = await SellAsync(CreateDraft((product, 4)));
        var item = sale.Items[0].Id;
        Assert.True((await Sales.ReturnAsync(sale.Id, [new ReturnLine(item, 1)], "Não serviu", Token)).Succeeded);
        sale = (await Sales.ReturnAsync(sale.Id, [new ReturnLine(item, 1, IsDamaged: true)], "Rasgou", Token)).Value!;
        Assert.Equal((SaleStatus.PartiallyReturned, 100m, 100m, 2), (sale.Status, sale.ReturnedTotal, sale.NetReceived, sale.Returns.Count));
        Assert.Equal(7, await GetStockAsync(product));

        Assert.Equal("sale.cancel.reason", (await Sales.CancelAsync(sale.Id, string.Empty, Token)).Issues[0].Code);
        sale = (await Sales.CancelAsync(sale.Id, "Cliente desistiu", Token)).Value!;
        Assert.Equal((SaleStatus.Cancelled, PaymentStatus.Cancelled, 200m), (sale.Status, sale.PaymentStatus, sale.Total));
        Assert.Equal(9, await GetStockAsync(product));
        Assert.Equal("sale.cancel.repeated", (await Sales.CancelAsync(sale.Id, "De novo", Token)).Issues[0].Code);
        var movements = await GetMovementsAsync(product);
        Assert.Equal([10m, -4m, 1m, 1m, -1m, 2m], movements.Select(movement => movement.Quantity));
        Assert.Equal([10m, 6m, 7m, 8m, 7m, 9m], movements.Select(movement => movement.Balance));
    }

    [Fact]
    public async Task Canceladas_e_pendentes_nao_contam_como_recebidas()
    {
        var product = await AddProductAsync("Boné", 50, stock: 20);
        await SellAsync(CreateDraft((product, 1)));
        var pending = CreateDraft((product, 2));
        pending.Payments[0].ReceivedAmount = 0;
        await SellAsync(pending);
        var cancelled = await SellAsync(CreateDraft((product, 3)));
        await Sales.CancelAsync(cancelled.Id, "Erro", Token);
        Assert.Equal(new SaleSummary(2, 150, 50, 100, 0, Clock.Now.UtcDateTime), await Sales.SummarizeAsync(new SaleFilter(), Token));
    }

    [Fact]
    public async Task Vendas_sao_filtradas_por_tudo_o_que_a_tela_oferece()
    {
        var category = new Category { Name = "Camisas" };
        await App.Get<ICategoryService>().SaveAsync(category, Token);
        var shirt = await AddProductAsync("Camisa", 80, change: family => family.CategoryId = category.Id);
        var hat = await AddProductAsync("Boné", 50);
        var ana = (await Customers.SaveAsync(new Customer { Name = "Ana" }, Token)).Value!;
        await SellAsync(CreateDraft((shirt, 1)) with { CustomerId = ana.Id });
        Clock.Now = Clock.Now.AddDays(1);
        await SellAsync(CreateDraft((hat, 1)) with { Payments = [new SalePayment { Method = PaymentMethod.Pix, Amount = 50 }] });
        Clock.Now = Clock.Now.AddDays(1);
        var third = await SellAsync(CreateDraft((hat, 1), (shirt, 1)));
        await Sales.ReturnAsync(third.Id, [new ReturnLine(third.Items[0].Id, 1)], "Troca", Token);

        async Task<IReadOnlyList<long>> FindAsync(SaleFilter filter) =>
            [.. (await Sales.SearchAsync(filter, PageRequest.All, Token)).Items.Select(sale => sale.Number)];
        Assert.Equal([3L, 2L, 1L], await FindAsync(new SaleFilter()));
        Assert.Equal([1L], await FindAsync(new SaleFilter { Text = "ana" }));
        Assert.Equal([2L], await FindAsync(new SaleFilter { Text = "000002" }));
        Assert.Equal([1L], await FindAsync(new SaleFilter { CustomerId = ana.Id }));
        Assert.Equal([3L, 1L], await FindAsync(new SaleFilter { CategoryId = category.Id }));
        Assert.Equal([3L, 2L], await FindAsync(new SaleFilter { FamilyId = hat.FamilyId }));
        Assert.Equal([2L], await FindAsync(new SaleFilter { Method = PaymentMethod.Pix }));
        Assert.Equal([2L], await FindAsync(new SaleFilter { PaymentStatus = PaymentStatus.Pending }));
        Assert.Equal([3L], await FindAsync(new SaleFilter { Status = SaleStatus.PartiallyReturned }));
        Assert.Equal([2L, 1L], await FindAsync(new SaleFilter { Period = new DateRange(new(2026, 12, 14), new(2026, 12, 15)) }));
    }

    [Fact]
    public async Task Produto_vendido_nao_pode_ser_excluido_nem_a_venda()
    {
        var product = await AddProductAsync("Boné", 50);
        await SellAsync(CreateDraft((product, 1)));
        Assert.Equal(new CatalogRemoval(0, 1), await Catalog.DeleteAsync([product.FamilyId], Token));
        await using var context = await OpenDatabaseAsync();
        await Assert.ThrowsAsync<SqliteException>(() => context.Database.ExecuteSqlRawAsync("DELETE FROM \"Sales\"", Token));
    }

    [Fact]
    public async Task Vendas_simultaneas_nunca_vendem_mais_do_que_ha()
    {
        var product = await AddProductAsync("Boné", 50, stock: 25);
        using var companion = await OpenCompanionAsync();
        ISaleService[] services = [Sales, companion.Get<ISaleService>()];
        var results = new ConcurrentBag<OperationResult<Sale>>();
        await Parallel.ForEachAsync(Enumerable.Range(0, 40), Token, async (number, cancellation) =>
            results.Add(await services[number % 2].RegisterAsync(CreateDraft((product, 1)), cancellation)));

        var sold = results.Where(result => result.Succeeded).Select(result => result.Value!.Number).Order();
        Assert.Equal(Enumerable.Range(1, 25).Select(number => (long)number), sold);
        Assert.All(results.Where(result => !result.Succeeded), result => Assert.Equal("stock.shortage", result.Issues[0].Code));
        Assert.Equal(0, await GetStockAsync(product));
    }

    [Fact]
    public async Task Tudo_continua_gravado_depois_de_fechar_e_abrir()
    {
        var product = await AddProductAsync("Boné", 50);
        await SellAsync(CreateDraft((product, 1)));
        App.Close();
        using var reopened = new AppFixture(App.BaseDirectory, clock: Clock);
        await StartAsync(reopened);
        Assert.Equal(1, (await reopened.Get<ISaleService>().SearchAsync(new SaleFilter(), PageRequest.All, Token)).TotalCount);
        Assert.Equal(9, (await reopened.Get<ICatalogService>().FindAsync(product.FamilyId, Token))!.Stock);
    }
}
