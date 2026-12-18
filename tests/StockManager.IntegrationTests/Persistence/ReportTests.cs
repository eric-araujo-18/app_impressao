using System.Text;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Reports;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Persistence;

/// <summary>Números da tela inicial e dos relatórios, conferidos contra vendas feitas no teste.</summary>
public sealed class ReportTests : StoreTest
{
    private static readonly DateTimeOffset FirstDay = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Today = new(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateRange December = new(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));

    private IReportService Reports => App.Get<IReportService>();

    [Fact]
    public async Task Vendas_por_dia_produto_cliente_e_modalidade_batem_com_as_vendas()
    {
        var store = await CreateStoreAsync();

        Assert.Equal(
            [
                "01/12/2026 | 1 | 1 | R$ 0,00 | R$ 59,90 | R$ 59,90 | R$ 59,90 | R$ 0,00 | R$ 24,50 | R$ 35,40",
                "14/12/2026 | 1 | 2 | R$ 9,00 | R$ 0,00 | R$ 160,00 | R$ 100,00 | R$ 60,00 |  | ",
                "Total | 2 | 3 | R$ 9,00 | R$ 59,90 | R$ 219,90 | R$ 159,90 | R$ 60,00 |  | ",
            ],
            await LinesAsync(ReportKind.SalesByDay, December));

        var belt = store.Discounted.Items.Single(item => item.ProductName == "Cinto de couro").Total;
        var cap = store.Discounted.Items.Single(item => item.ProductName == "Boné").Total;
        Assert.Equal(160m, belt + cap);
        var byProduct = await BuildAsync(ReportKind.SalesByProduct, December);
        Assert.Equal(["Cinto de couro", "Camiseta básica", "Boné"], byProduct.Rows.Select(row => row.Cells[1]));
        Assert.Equal(
            [1m, 0m, belt, 61m, belt - 61, Math.Round((belt - 61) / belt * 100, 1, MidpointRounding.AwayFromZero)],
            byProduct.Rows[0].Cells.Skip(3));
        Assert.Equal([1m, 1m, 59.90m, 24.50m, 35.40m, 59.1m], byProduct.Rows[1].Cells.Skip(3));
        Assert.Equal([1m, 0m, cap, null, null, null], byProduct.Rows[2].Cells.Skip(3));
        Assert.Equal(["Total", null, null, 3m, 1m, 219.90m, null, null, null], byProduct.Totals!.Cells);
        Assert.Contains(ReportService.EstimateNote, byProduct.Notes);
        Assert.Contains(byProduct.Notes, note => note.Contains("sem custo cadastrado", StringComparison.Ordinal));

        var shirtsOnly = await BuildAsync(ReportKind.SalesByProduct, December, store.Shirts.Id);
        Assert.Equal("Camiseta básica", Assert.Single(shirtsOnly.Rows).Cells[1]);
        Assert.Equal("De 01/12/2026 a 31/12/2026 · Categoria Camisetas", shirtsOnly.Scope);

        Assert.Equal(
            [
                "Consumidor não identificado | 1 | 2 | R$ 160,00 | R$ 100,00 | R$ 60,00 | 14/12/2026",
                "Ana Souza | 1 | 1 | R$ 59,90 | R$ 59,90 | R$ 0,00 | 01/12/2026",
                "Total | 2 | 3 | R$ 219,90 | R$ 159,90 | R$ 60,00 | ",
            ],
            await LinesAsync(ReportKind.SalesByCustomer, December));

        var byMethod = await BuildAsync(ReportKind.SalesByMethod, December);
        Assert.Equal(
            [
                "PIX | 1 | R$ 100,00 | R$ 100,00 | R$ 0,00",
                "Dinheiro | 1 | R$ 119,80 | R$ 119,80 | R$ 0,00",
                "Cartão de crédito | 1 | R$ 60,00 | R$ 0,00 | R$ 60,00",
                "Total | 3 | R$ 279,80 | R$ 219,80 | R$ 60,00",
            ],
            Lines(byMethod));
        Assert.Contains(byMethod.Notes, note => note.Contains("R$ 59,90 voltaram para os clientes", StringComparison.Ordinal));

        // Só o dia de hoje: a venda cancelada não conta.
        Assert.Equal(
            ["14/12/2026 | 1 | 2 | R$ 9,00 | R$ 0,00 | R$ 160,00 | R$ 100,00 | R$ 60,00 |  | ", "Total | 1 | 2 | R$ 9,00 | R$ 0,00 | R$ 160,00 | R$ 100,00 | R$ 60,00 |  | "],
            await LinesAsync(ReportKind.SalesByDay, DateRange.Day(new DateOnly(2026, 12, 14))));
        Assert.Empty((await BuildAsync(ReportKind.SalesByDay, DateRange.Day(new DateOnly(2026, 12, 13)))).Rows);
    }

    [Fact]
    public async Task Mais_e_menos_vendidos_descontos_e_recebimentos()
    {
        var store = await CreateStoreAsync();
        var belt = store.Discounted.Items.Single(item => item.ProductName == "Cinto de couro").Total;
        var cap = store.Discounted.Items.Single(item => item.ProductName == "Boné").Total;

        var best = await BuildAsync(ReportKind.BestSellers, December);
        Assert.Equal(
            [
                $"1 |  | Cinto de couro |  |  | 1 | {BrazilianFormat.Money(belt)}",
                "2 |  | Camiseta básica | P | Preta | 1 | R$ 59,90",
                $"3 |  | Boné |  |  | 1 | {BrazilianFormat.Money(cap)}",
                "Total |  |  |  |  | 3 | R$ 219,90",
            ],
            Lines(best, withoutCodes: true));

        Assert.Equal(
            ["Camiseta básica · M · Preta", "Meia", "Boné", "Camiseta básica · P · Preta", "Cinto de couro"],
            (await BuildAsync(ReportKind.LeastSold, December)).Rows.Select(row => Name(row, nameColumn: 1, sizeColumn: 2)));

        Assert.Equal(
            ["000002 | 14/12/2026 12:00 | Consumidor não identificado | R$ 169,00 | R$ 0,00 | R$ 0,00 | R$ 9,00 | R$ 9,00 | 5,3% |  | " + store.Seller],
            (await LinesAsync(ReportKind.Discounts, December)).Take(1));

        var receivables = await BuildAsync(ReportKind.Receivables, December);
        Assert.Equal(
            [
                "000001 | 01/12/2026 10:00 | Ana Souza | R$ 59,90 | R$ 59,90 | R$ 0,00 | Pago | Dinheiro",
                "000002 | 14/12/2026 12:00 | Consumidor não identificado | R$ 160,00 | R$ 100,00 | R$ 60,00 | Parcialmente pago | PIX, Cartão de crédito",
                "Total |  |  | R$ 219,90 | R$ 159,90 | R$ 60,00 |  | ",
            ],
            Lines(receivables));
        Assert.Contains("1 venda do período tem valor a receber.", receivables.Notes);
    }

    [Fact]
    public async Task Sem_categorias_os_relatorios_nao_tem_a_coluna_nem_o_filtro()
    {
        var store = await CreateStoreAsync();
        await App.Get<ISettingsService>().UpdateAsync(settings => settings with { Store = settings.Store with { UsesCategories = false } }, Token);

        var byProduct = await BuildAsync(ReportKind.SalesByProduct, December, store.Shirts.Id);
        Assert.DoesNotContain(byProduct.Columns, column => column.Header == "Categoria");
        Assert.Equal("De 01/12/2026 a 31/12/2026", byProduct.Scope);
        Assert.Equal(["Cinto de couro", "Camiseta básica", "Boné"], byProduct.Rows.Select(row => row.Cells[1]));
        Assert.Equal(1m, byProduct.Rows[0].Cells[2]);

        var position = await BuildAsync(ReportKind.StockPosition, December);
        Assert.DoesNotContain(position.Columns, column => column.Header == "Categoria");
        Assert.Equal(5, position.Rows.Count);
    }

    [Fact]
    public async Task Estoque_abaixo_do_minimo_parados_e_movimentacoes()
    {
        await CreateStoreAsync();

        var position = await BuildAsync(ReportKind.StockPosition, December);
        Assert.Equal("Posição em 14/12/2026 às 12:00", position.Scope);
        Assert.Equal(
            [
                "Boné | 4 |  |  | R$ 40,00 | R$ 160,00",
                "Camiseta básica · P · Preta | 9 | R$ 24,50 | R$ 220,50 | R$ 59,90 | R$ 539,10",
                "Camiseta básica · M · Preta | 3 | R$ 24,50 | R$ 73,50 | R$ 59,90 | R$ 179,70",
                "Cinto de couro | 1 | R$ 61,00 | R$ 61,00 | R$ 129,00 | R$ 129,00",
                "Meia | 0 | R$ 5,00 | R$ 0,00 | R$ 15,00 | R$ 0,00",
            ],
            position.Rows.Select(row => $"{Name(row, 1, 2)} | {Display(position, row, 5)} | {Display(position, row, 6)} | {Display(position, row, 7)} | {Display(position, row, 8)} | {Display(position, row, 9)}"));
        Assert.Equal([17m, null, null, null, 1007.80m], position.Totals!.Cells.Skip(5));
        Assert.Contains(position.Notes, note => note.Contains("sem custo cadastrado", StringComparison.Ordinal));

        var below = await BuildAsync(ReportKind.BelowMinimum, December);
        Assert.Equal(
            ["Meia | 0 | 0 | 0 | Sem estoque", "Camiseta básica · M · Preta | 3 | 3 | 0 | Estoque baixo"],
            below.Rows.Select(row => $"{Name(row, 1, 2)} | {Display(below, row, 5)} | {Display(below, row, 6)} | {Display(below, row, 7)} | {row.Cells[8]}"));
        Assert.Null(below.Totals);

        var idle = await BuildAsync(ReportKind.IdleProducts, DateRange.Day(new DateOnly(2026, 12, 14)));
        Assert.Equal(
            ["Camiseta básica · M · Preta | Nunca vendido", "Camiseta básica · P · Preta | 01/12/2026"],
            idle.Rows.Select(row => $"{Name(row, 1, 2)} | {row.Cells[6]}"));

        var movements = await BuildAsync(ReportKind.Movements, DateRange.Day(new DateOnly(2026, 12, 14)));
        Assert.Equal(
            ["Cinto de couro | Venda | -1", "Boné | Venda | -1", "Camiseta básica · M · Preta | Venda | -1", "Camiseta básica · M · Preta | Cancelamento de venda | +1"],
            movements.Rows.Select(row => $"{row.Cells[2]} | {row.Cells[3]} | {Display(movements, row, 4)}"));
        Assert.Equal(["Entradas: 1. Saídas: 3. Nenhuma movimentação é apagada."], movements.Notes);
    }

    [Fact]
    public async Task Tela_inicial_mostra_estoque_e_vendas_do_dia_e_do_mes()
    {
        await CreateStoreAsync();
        var dashboard = await Reports.GetDashboardAsync(Token);
        Assert.Equal((4, 5, 1, 1, 1), (dashboard.Products, dashboard.Variations, dashboard.LowStock, dashboard.OutOfStock, dashboard.Customers));
        var sales = dashboard.Sales!;
        Assert.Equal((new SalesFigure(1, 160), new SalesFigure(2, 219.90m)), (sales.Today, sales.Month));
        Assert.Equal((9m, 60m, 1), (sales.MonthDiscounts, sales.Outstanding, sales.PendingSales));
        Assert.Equal(
            ["Cinto de couro", "Camiseta básica · P · Preta", "Boné"],
            sales.TopSellers.Select(seller => seller.Name));
    }

    [Fact]
    public async Task Relatorios_e_valores_de_vendas_pedem_permissao_e_custos_ficam_com_quem_pode()
    {
        await CreateStoreAsync();
        var (admin, _) = await CreateAccountsAsync();

        // Davi, funcionário, vê as contagens, mas não os valores de vendas nem os relatórios.
        var dashboard = await Reports.GetDashboardAsync(Token);
        Assert.Equal(4, dashboard.Products);
        Assert.Null(dashboard.Sales);
        Assert.Equal(AccessControl.DeniedCode, (await Reports.BuildAsync(new ReportRequest(ReportKind.SalesByDay, December), Token)).Issues[0].Code);

        await ConfigureAsync(store => store with { EmployeePermissions = [.. store.EmployeePermissions, AccessRight.ViewReports] });
        var table = await BuildAsync(ReportKind.SalesByDay, December);
        Assert.DoesNotContain(table.Columns, column => column.Header.Contains("Custo", StringComparison.Ordinal) || column.Header.Contains("Margem", StringComparison.Ordinal));
        Assert.DoesNotContain(ReportService.EstimateNote, table.Notes);
        Assert.Equal(AccessControl.DeniedCode, (await Reports.ExportAsync(table, Token)).Issues[0].Code);

        using (Access.Authorize(admin))
        {
            var file = (await Reports.ExportAsync(table, Token)).Value!;
            Assert.Equal("Vendas por dia 2026-12-14.csv", file.FileName);
            var lines = Encoding.UTF8.GetString(file.Content).TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(
                [
                    "Dia;Vendas;Peças;Descontos;Devoluções;Total vendido;Recebido;A receber",
                    "01/12/2026;1;1;0,00;59,90;59,90;59,90;0,00",
                    "14/12/2026;1;2;9,00;0,00;160,00;100,00;60,00",
                    "Total;2;3;9,00;59,90;219,90;159,90;60,00",
                ],
                lines);
        }
    }

    /// <summary>
    /// Loja com três produtos e uma meia sem estoque; em 1º/12 Ana compra duas camisetas e devolve uma; hoje, 14/12, uma venda com
    /// desconto e pagamento dividido, metade pendente, e outra cancelada.
    /// </summary>
    private async Task<SampleSales> CreateStoreAsync()
    {
        Clock.Now = FirstDay;
        await App.Get<ISettingsService>().UpdateAsync(settings => settings with { Store = settings.Store with { UsesCategories = true } }, Token);
        var shirts = new Category { Name = "Camisetas" };
        Assert.True((await App.Get<ICategoryService>().SaveAsync(shirts, Token)).Succeeded);
        var family = new ProductFamily
        {
            Name = "Camiseta básica",
            Price = 59.90m,
            Cost = 24.50m,
            MinimumStock = 3,
            CategoryId = shirts.Id,
            Variations = [new() { Size = "P", Color = "Preta" }, new() { Size = "M", Color = "Preta" }],
        };
        family = await SaveAsync(family, new Dictionary<Guid, decimal> { [family.Variations[0].PublicId] = 10, [family.Variations[1].PublicId] = 3 });
        var (small, medium) = (family.Variations[0], family.Variations[1]);
        var belt = await AddProductAsync("Cinto de couro", 129, stock: 2, change: product => product.Cost = 61);
        var cap = await AddProductAsync("Boné", 40, stock: 5);
        await AddProductAsync("Meia", 15, stock: 0, change: product => product.Cost = 5);
        var ana = (await Customers.SaveAsync(new Customer { Name = "Ana Souza" }, Token)).Value!;

        Clock.Now = FirstDay.AddHours(1);
        var first = await SellAsync(CreateDraft((small, 2)) with { CustomerId = ana.Id });
        Clock.Now = FirstDay.AddDays(1);
        Assert.True((await Sales.ReturnAsync(first.Id, [new ReturnLine(first.Items[0].Id, 1)], "Não serviu", Token)).Succeeded);

        Clock.Now = Today;
        var discounted = await SellAsync(new SaleDraft
        {
            Items = [new(belt.Id, 1, Discount.None), new(cap.Id, 1, Discount.None)],
            Discount = Discount.Amount(9),
            ExpectedTotal = 160,
            Payments = [Paid(PaymentMethod.Pix, 100), new SalePayment { Method = PaymentMethod.CreditCard, Amount = 60 }],
        });
        var cancelled = await SellAsync(CreateDraft((medium, 1)));
        Assert.True((await Sales.CancelAsync(cancelled.Id, "Cliente desistiu", Token)).Succeeded);
        return new SampleSales(shirts, discounted, discounted.RegisteredBy);
    }

    private async Task<ReportTable> BuildAsync(ReportKind kind, DateRange period, int? categoryId = null)
    {
        var result = await Reports.BuildAsync(new ReportRequest(kind, period, categoryId), Token);
        Assert.True(result.Succeeded, result.ErrorMessage);
        return result.Value!;
    }

    private async Task<IReadOnlyList<string>> LinesAsync(ReportKind kind, DateRange period) => Lines(await BuildAsync(kind, period));

    /// <summary>Cada linha como aparece na tela, com as colunas separadas por " | ", e os totais no fim.</summary>
    private static List<string> Lines(ReportTable table, bool withoutCodes = false)
    {
        IEnumerable<ReportRow> rows = table.Totals is { } totals ? [.. table.Rows, totals] : table.Rows;
        return
        [
            .. rows.Select(row => string.Join(
                " | ",
                row.Cells.Select((value, index) => withoutCodes && table.Columns[index].Header == "Código" ? string.Empty : ReportFormat.ForDisplay(table.Columns[index], value)))),
        ];
    }

    private static string Display(ReportTable table, ReportRow row, int column) => ReportFormat.ForDisplay(table.Columns[column], row.Cells[column]);

    /// <summary>"Produto · tamanho · cor", com as colunas de produto, tamanho e cor que começam em <paramref name="sizeColumn"/>.</summary>
    private static string Name(ReportRow row, int nameColumn, int sizeColumn) => string.Join(
        " · ", new[] { row.Cells[nameColumn], row.Cells[sizeColumn], row.Cells[sizeColumn + 1] }.Cast<string>().Where(part => part.Length > 0));

    private sealed record SampleSales(Category Shirts, Sale Discounted, string Seller);
}
