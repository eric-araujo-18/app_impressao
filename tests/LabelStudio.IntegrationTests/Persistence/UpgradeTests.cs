using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Application.UseCases;
using LabelStudio.Domain.Entities;
using LabelStudio.Infrastructure.Persistence;
using LabelStudio.IntegrationTests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LabelStudio.IntegrationTests.Persistence;

/// <summary>Bancos gravados pela versão 1.0.0 abertos por esta.</summary>
public sealed class UpgradeTests : IDisposable
{
    private const string FirstVersion = "20261213183830_Inicial";

    private readonly AppFixture _app = new();

    private static CancellationToken Token => AppFixture.Token;

    public void Dispose() => _app.Dispose();

    /// <summary>Banco como a versão 1.0.0 o deixaria: códigos em branco, repetidos e um produto já excluído.</summary>
    private async Task CreateFirstVersionAsync()
    {
        Directory.CreateDirectory(_app.BaseDirectory);
        await using var context = await OpenAsync();
        await context.GetService<IMigrator>().MigrateAsync(FirstVersion, Token);
        await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "Products" ("Id", "Name", "Code", "PriceCents", "Size", "Color", "Barcode", "CreatedAtUtc", "UpdatedAtUtc", "SearchText")
            VALUES
                (3, 'Camiseta básica', 'CAM-1', 5990, 'M', 'Azul', '7891234567895', '2026-01-02 10:00:00', '2026-01-03 11:30:00.1234567', 'CAMISETA BASICA'),
                (5, 'Camiseta básica', 'cam-1', 5990, 'G', 'Azul', '789', '2026-01-02 10:00:00', '2026-01-02 10:00:00', 'CAMISETA BASICA'),
                (6, 'Boné', '', NULL, '', '', '', '2026-01-02 10:00:00', '2026-01-02 10:00:00', 'BONE'),
                (7, 'Meia', '', 0, '', '', '789', '2026-01-02 10:00:00', '2026-01-02 10:00:00', 'MEIA'),
                (9, 'Cinto', 'CIN-1', 100, '', '', '', '2026-01-02 10:00:00', '2026-01-02 10:00:00', 'CINTO');
            DELETE FROM "Products" WHERE "Id" = 9;
            """,
            Token);
        SqliteConnection.ClearAllPools();
    }

    private Task<LabelStudioDbContext> OpenAsync() =>
        _app.Get<IDbContextFactory<LabelStudioDbContext>>().CreateDbContextAsync(Token);

    [Fact]
    public async Task Produtos_da_primeira_versao_sao_preservados_com_os_mesmos_identificadores()
    {
        await CreateFirstVersionAsync();
        Assert.Equal(DatabaseStartupState.Ready, (await _app.Get<StartupUseCase>().ExecuteAsync(Token)).Database.State);

        var products = (await _app.Get<IProductService>().SearchAsync(null, Token)).OrderBy(product => product.Id).ToList();
        Assert.Equal([3, 5, 6, 7], products.Select(product => product.Id));
        var shirt = products[0];
        Assert.Equal(("Camiseta básica", "CAM-1", 59.9m, "M", "Azul", "7891234567895"), (shirt.Name, shirt.Code, shirt.Price, shirt.Size, shirt.Color, shirt.Barcode));
        Assert.Equal(new DateTime(2026, 1, 3, 11, 30, 0, DateTimeKind.Utc).AddTicks(1234567), shirt.UpdatedAtUtc);
        Assert.Equal([null, 0m], products.Skip(2).Select(product => product.Price));

        Assert.All(products, product => Assert.Equal((product.Id, product.Name, product.Code), (product.FamilyId, product.Family!.Name, product.Family.Code)));
        Assert.All(products, product => Assert.True(product is { Stock: 0, IsAvailable: true, Cost: null }));

        // Os campos de atacado chegam vazios: o produto antigo não tem preço de atacado até alguém informar um.
        Assert.All(products, product => Assert.True(product.Family is { WholesalePrice: null, WholesaleMinimum: 0 }));
        Assert.Equal(8, products.SelectMany(product => new[] { product.PublicId, product.Family!.PublicId }).Distinct().Count());
        Assert.Single(Directory.GetFiles(_app.Location.BackupsDirectory, "*antes da atualização*"));
    }

    [Fact]
    public async Task Codigos_repetidos_sao_sinalizados_e_nao_impedem_editar_o_produto()
    {
        await CreateFirstVersionAsync();
        await _app.Get<StartupUseCase>().ExecuteAsync(Token);
        var service = _app.Get<IProductService>();
        var products = (await service.SearchAsync(null, Token)).ToDictionary(product => product.Id);
        Assert.Equal([5, 7], products.Values.Where(product => product.HasRepeatedCodes).Select(product => product.Id).Order());

        var repeated = products[5];
        repeated.Price = 40;
        var saved = await service.SaveAsync(repeated, Token);
        Assert.True(saved.Succeeded, saved.ErrorMessage);
        Assert.True(saved.Value!.HasRepeatedCodes);

        saved.Value.Code = "CAM-2";
        var corrected = await service.SaveAsync(saved.Value, Token);
        Assert.True(corrected.Value!.HasRepeatedCodes, "O código de barras ainda se repete.");
        corrected.Value.Barcode = "";
        Assert.False((await service.SaveAsync(corrected.Value, Token)).Value!.HasRepeatedCodes);
        Assert.False(Assert.Single(await service.GetByIdsAsync([7], Token)).HasRepeatedCodes);
    }

    [Fact]
    public async Task Gerar_codigos_preenche_os_vazios_e_troca_so_os_repetidos()
    {
        await CreateFirstVersionAsync();
        await _app.Get<StartupUseCase>().ExecuteAsync(Token);
        var catalog = _app.Get<ICatalogRepository>();
        Assert.Equal(3, await catalog.CountMissingCodesAsync(Token));
        Assert.Equal(3, await catalog.GenerateMissingCodesAsync(DateTime.UtcNow, Token));
        Assert.Equal(0, await catalog.CountMissingCodesAsync(Token));

        var products = (await _app.Get<IProductService>().SearchAsync(null, Token)).ToDictionary(product => product.Id);
        Assert.Equal(("CAM-1", "7891234567895"), (products[3].Code, products[3].Barcode));
        Assert.Equal(("PRD-000001", "789"), (products[5].Code, products[5].Barcode));
        Assert.Equal(("PRD-000002", "1000000001"), (products[6].Code, products[6].Barcode));
        Assert.Equal(("PRD-000003", "1000000002"), (products[7].Code, products[7].Barcode));
    }

    [Fact]
    public async Task Identificador_de_produto_excluido_nao_e_reaproveitado()
    {
        await CreateFirstVersionAsync();
        await _app.Get<StartupUseCase>().ExecuteAsync(Token);
        var added = await _app.Get<IProductService>().SaveAsync(new Product { Name = "Novo" }, Token);
        Assert.Equal((10, 10), (added.Value!.Id, added.Value.FamilyId));
    }

    [Fact]
    public async Task Estrutura_das_migracoes_e_igual_a_do_modelo()
    {
        await _app.Get<StartupUseCase>().ExecuteAsync(Token);
        await using var migrated = await OpenAsync();
        var created = new DbContextOptionsBuilder<LabelStudioDbContext>().UseSqlite($"Data Source={Path.Combine(_app.BaseDirectory, "modelo.db")}");
        await using var model = new LabelStudioDbContext(created.Options);
        await model.Database.EnsureCreatedAsync(Token);
        Assert.Equal(await DescribeAsync(model), await DescribeAsync(migrated));
    }

    [Fact]
    public async Task Movimentacoes_vendas_e_caixa_nao_podem_ser_apagados_nem_por_fora_do_programa()
    {
        await _app.Get<StartupUseCase>().ExecuteAsync(Token);
        await using var context = await OpenAsync();
        var triggers = await context.Database.SqlQueryRaw<string>("SELECT name FROM sqlite_master WHERE type = 'trigger' ORDER BY name").ToListAsync(Token);
        Assert.Equal(
            [
                "TR_CashEntries_NoDelete", "TR_CashSessions_NoDelete", "TR_PayablePayments_NoDelete", "TR_Payables_NoDelete",
                "TR_PaymentReceipts_NoDelete", "TR_Sales_NoDelete", "TR_StockMovements_NoDelete", "TR_StockMovements_NoUpdate",
            ],
            triggers);
    }

    /// <summary>Colunas, chaves e índices em texto, sem depender da ordem em que foram criados.</summary>
    private static async Task<IReadOnlyList<string>> DescribeAsync(LabelStudioDbContext context)
    {
        var structure = await context.Database.SqlQueryRaw<string>(
            """
            SELECT t.name || '.' || c.name || ' ' || c.type || ' ' || c."notnull" || ' ' || coalesce(c.dflt_value, '-') || ' ' || c.pk AS Value
            FROM sqlite_master t, pragma_table_xinfo(t.name) c WHERE t.type = 'table' AND t.name NOT LIKE '%EF%' AND t.name NOT LIKE 'sqlite%'
            UNION ALL
            SELECT t.name || '.' || f."from" || ' -> ' || f."table" || '.' || f."to" || ' ' || f.on_delete
            FROM sqlite_master t, pragma_foreign_key_list(t.name) f WHERE t.type = 'table'
            UNION ALL
            SELECT i.name || ' ' || l."unique" || ' ' || group_concat(x.name || ':' || x.coll, ',') || ' ' || coalesce(i.sql, '')
            FROM sqlite_master i, pragma_index_list(i.tbl_name) l, pragma_index_xinfo(i.name) x
            WHERE i.type = 'index' AND l.name = i.name AND x.key = 1 AND i.tbl_name NOT LIKE '%EF%' GROUP BY i.name
            """).ToListAsync(Token);
        return [.. structure.Order(StringComparer.Ordinal)];
    }
}
