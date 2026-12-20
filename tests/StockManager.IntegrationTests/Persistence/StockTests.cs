using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Persistence;

/// <summary>Saldo e movimentações: um nunca muda sem a outra.</summary>
public sealed class StockTests : StoreTest
{
    private Task<OperationResult> RegisterAsync(Product product, StockMovementKind kind, decimal quantity, string reason = "Teste") =>
        Stock.RegisterAsync(new StockEntry(product.Id, kind, quantity, reason), Token);

    [Fact]
    public async Task Entradas_saidas_e_ajustes_explicam_o_saldo()
    {
        var product = await AddProductAsync("Boné", 50, stock: 10);
        Assert.True((await RegisterAsync(product, StockMovementKind.Purchase, 5)).Succeeded);
        Assert.True((await RegisterAsync(product, StockMovementKind.Withdrawal, 2)).Succeeded);
        Assert.True((await RegisterAsync(product, StockMovementKind.Loss, 1)).Succeeded);
        Assert.True((await RegisterAsync(product, StockMovementKind.Damage, 1)).Succeeded);
        Assert.True((await RegisterAsync(product, StockMovementKind.CustomerReturn, 1)).Succeeded);
        Assert.True((await Stock.AdjustAsync(product.Id, 8, "Contagem", cancellationToken: Token)).Succeeded);

        Assert.Equal(8, await GetStockAsync(product));
        var movements = await GetMovementsAsync(product);
        Assert.Equal([10m, 5m, -2m, -1m, -1m, 1m, -4m], movements.Select(movement => movement.Quantity));
        Assert.Equal([10m, 15m, 13m, 12m, 11m, 12m, 8m], movements.Select(movement => movement.Balance));
        Assert.Equal((MovementOrigin.ProductForm, MovementOrigin.Manual), (movements[0].Origin, movements[1].Origin));
        Assert.All(movements, movement => Assert.NotEqual(string.Empty, movement.RegisteredBy));
    }

    [Fact]
    public async Task Saida_maior_que_o_saldo_e_recusada_mesmo_quando_a_loja_vende_sem_estoque()
    {
        await ConfigureAsync(store => store with { AllowsNegativeStock = true });
        var product = await AddProductAsync("Boné", 50, stock: 2);
        var refused = await RegisterAsync(product, StockMovementKind.Withdrawal, 3);
        Assert.Equal("stock.shortage", Assert.Single(refused.Issues).Code);
        Assert.Contains("há 2 e foram pedidos 3", refused.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(2, await GetStockAsync(product));
        Assert.Single(await GetMovementsAsync(product));

        // Uma entrada em um saldo que a venda deixou negativo é sempre aceita, mesmo que não o zere.
        await SellAsync(CreateDraft((product, 5)));
        Assert.Equal(-3, await GetStockAsync(product));
        Assert.True((await RegisterAsync(product, StockMovementKind.Purchase, 1)).Succeeded);
        Assert.Equal(-2, await GetStockAsync(product));
    }

    [Fact]
    public async Task Lancamento_sem_efeito_ou_impossivel_e_recusado()
    {
        var product = await AddProductAsync("Boné", 50, stock: 2);
        Assert.Equal("stock.adjustment.same", (await Stock.AdjustAsync(product.Id, 2, "Contagem", cancellationToken: Token)).Issues[0].Code);
        Assert.Equal(
            "stock.cost.negative",
            (await Stock.RegisterAsync(new StockEntry(product.Id, StockMovementKind.Purchase, 1, string.Empty, UnitCost: -1), Token)).Issues[0].Code);
        Assert.Equal("stock.initial.repeated", (await RegisterAsync(product, StockMovementKind.InitialStock, 1)).Issues[0].Code);
        Assert.Equal("stock.kind", (await RegisterAsync(product, StockMovementKind.Sale, 1)).Issues[0].Code);
        Assert.Equal("stock.missing", (await Stock.RegisterAsync(new StockEntry(999, StockMovementKind.Purchase, 1, "x"), Token)).Issues[0].Code);
        Assert.Single(await GetMovementsAsync(product));

        // O motivo é opcional: o tipo do lançamento já diz o essencial.
        Assert.True((await RegisterAsync(product, StockMovementKind.Loss, 1, " ")).Succeeded);
        Assert.Equal(1, await GetStockAsync(product));
    }

    [Fact]
    public async Task Quantidades_fracionadas_nao_acumulam_erro()
    {
        var product = await AddProductAsync("Tecido", 30, stock: 0, family => family.Unit = MeasureUnit.Meter);
        for (var count = 0; count < 10; count++)
        {
            Assert.True((await RegisterAsync(product, StockMovementKind.Purchase, 0.1m)).Succeeded);
        }

        Assert.Equal(1, await GetStockAsync(product));
        Assert.Equal("stock.quantity.fraction", (await RegisterAsync(product, StockMovementKind.Purchase, 0.0001m)).Issues[0].Code);
    }

    [Fact]
    public async Task Historico_e_filtrado_por_produto_tipo_e_dia_local()
    {
        var hat = await AddProductAsync("Boné", 50, stock: 5);
        var belt = await AddProductAsync("Cinto", 50, stock: 5);

        // 23h30 do dia 14 em Brasília já é dia 15 em UTC.
        Clock.Now = new DateTimeOffset(2026, 12, 15, 2, 30, 0, TimeSpan.Zero);
        await RegisterAsync(hat, StockMovementKind.Loss, 1);
        Clock.Now = new DateTimeOffset(2026, 12, 15, 3, 0, 0, TimeSpan.Zero);
        await RegisterAsync(belt, StockMovementKind.Loss, 2);

        async Task<IReadOnlyList<decimal>> FindAsync(MovementFilter filter) =>
            [.. (await Stock.GetMovementsAsync(filter, PageRequest.All, Token)).Items.Select(movement => movement.Quantity)];
        var day = new DateOnly(2026, 12, 14);
        Assert.Equal([-1m, 5m, 5m], await FindAsync(new MovementFilter { Period = DateRange.Day(day) }));
        Assert.Equal([-2m], await FindAsync(new MovementFilter { Period = DateRange.Day(day.AddDays(1)) }));
        Assert.Equal([-2m, -1m], await FindAsync(new MovementFilter { Kind = StockMovementKind.Loss }));
        Assert.Equal([-1m, 5m], await FindAsync(new MovementFilter { Text = "bone" }));
        Assert.Equal([-2m, 5m], await FindAsync(new MovementFilter { FamilyId = belt.FamilyId }));
    }

    [Fact]
    public async Task Banco_recusa_alterar_ou_apagar_uma_movimentacao()
    {
        await AddProductAsync("Boné", 50, stock: 5);
        await using var context = await OpenDatabaseAsync();
        foreach (var sql in new[] { "UPDATE \"StockMovements\" SET \"Reason\" = 'x'", "DELETE FROM \"StockMovements\"" })
        {
            await Assert.ThrowsAsync<SqliteException>(() => context.Database.ExecuteSqlRawAsync(sql, Token));
        }
    }

    [Fact]
    public async Task Lancamentos_simultaneos_dos_dois_aplicativos_somam_exatamente()
    {
        var product = await AddProductAsync("Boné", 50, stock: 100);
        using var companion = await OpenCompanionAsync();
        IStockRepository[] repositories = [App.Get<IStockRepository>(), companion.Get<IStockRepository>()];
        await Parallel.ForEachAsync(Enumerable.Range(0, 80), Token, async (number, cancellation) =>
        {
            var movement = new StockMovement
            {
                ProductId = product.Id,
                Kind = number % 4 == 0 ? StockMovementKind.Purchase : StockMovementKind.Withdrawal,
                Quantity = number % 4 == 0 ? 3 : -1,
                OccurredAtUtc = Clock.Now.UtcDateTime,
                Reason = "Simultâneo",
            };
            Assert.Empty(await repositories[number % 2].RegisterAsync([movement], cancellation));
        });

        Assert.Equal(100, await GetStockAsync(product));
        var balance = 0m;
        foreach (var movement in (await GetMovementsAsync(product)).OrderBy(movement => movement.Id))
        {
            Assert.Equal(balance += movement.Quantity, movement.Balance);
        }
    }
}
