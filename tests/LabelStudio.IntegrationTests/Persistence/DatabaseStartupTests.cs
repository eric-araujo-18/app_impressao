using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Application.UseCases;
using LabelStudio.Domain.Entities;
using LabelStudio.Infrastructure.Persistence;
using LabelStudio.IntegrationTests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.IntegrationTests.Persistence;

/// <summary>Primeira execução, atualização e recuperação do banco de dados.</summary>
public sealed class DatabaseStartupTests : IDisposable
{
    private readonly AppFixture _app = new();

    public void Dispose() => _app.Dispose();

    [Fact]
    public async Task Primeira_execucao_cria_banco_tabelas_e_modelos_de_exemplo()
    {
        var report = await _app.Get<StartupUseCase>().ExecuteAsync(AppFixture.Token);
        Assert.Equal(DatabaseStartupState.Created, report.Database.State);
        Assert.True(File.Exists(_app.Location.DatabaseFile));
        Assert.Equal(5, (await _app.Get<ITemplateService>().GetAllAsync(AppFixture.Token)).Count);

        var tables = await QueryAsync("SELECT name FROM sqlite_master WHERE type = 'table'");
        string[] expected = ["Products", "LabelTemplates", "LabelElements", "PrinterConfigurations", "PrintHistory", "ApplicationSettings"];
        Assert.All(expected, table => Assert.Contains(table, tables));
        Assert.Equal("wal", Assert.Single(await QueryAsync("PRAGMA journal_mode")));
    }

    [Fact]
    public async Task Migracoes_cobrem_todo_o_modelo()
    {
        await using var context = await _app.Get<IDbContextFactory<LabelStudioDbContext>>().CreateDbContextAsync(AppFixture.Token);
        Assert.False(context.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task Abrir_de_novo_preserva_os_dados_e_nao_recria_os_exemplos()
    {
        await _app.Get<StartupUseCase>().ExecuteAsync(AppFixture.Token);
        var templates = await _app.Get<ITemplateService>().GetAllAsync(AppFixture.Token);
        await _app.Get<ITemplateService>().DeleteAsync(templates[0].Id, AppFixture.Token);
        await _app.Get<IProductService>().SaveAsync(new Product { Name = "Camiseta", Price = 59.9m }, AppFixture.Token);

        using var second = new AppFixture(_app.BaseDirectory);
        var report = await second.Get<StartupUseCase>().ExecuteAsync(AppFixture.Token);
        Assert.Equal(DatabaseStartupState.Ready, report.Database.State);
        Assert.Equal(4, (await second.Get<ITemplateService>().GetAllAsync(AppFixture.Token)).Count);
        var product = Assert.Single(await second.Get<IProductService>().SearchAsync(null, AppFixture.Token));
        Assert.Equal(59.9m, product.Price);
        Assert.Equal(DateTimeKind.Utc, product.CreatedAtUtc.Kind);
    }

    [Fact]
    public async Task Banco_danificado_e_preservado_e_um_novo_e_criado()
    {
        Directory.CreateDirectory(_app.Location.DataDirectory);
        await File.WriteAllTextAsync(_app.Location.DatabaseFile, new string('x', 8192), AppFixture.Token);

        var report = await _app.Get<StartupUseCase>().ExecuteAsync(AppFixture.Token);
        Assert.Equal(DatabaseStartupState.Recovered, report.Database.State);
        Assert.Equal(8192, new FileInfo(report.Database.PreservedFile!).Length);
        Assert.Equal(5, (await _app.Get<ITemplateService>().GetAllAsync(AppFixture.Token)).Count);
    }

    [Fact]
    public async Task Dados_de_uma_versao_mais_nova_nao_sao_alterados()
    {
        await _app.Get<StartupUseCase>().ExecuteAsync(AppFixture.Token);
        await QueryAsync("INSERT INTO __EFMigrationsHistory VALUES ('20991231235959_Futura', '99.0.0')");

        using var second = new AppFixture(_app.BaseDirectory);
        var exception = await Assert.ThrowsAsync<DataStoreException>(() => second.Get<StartupUseCase>().ExecuteAsync(AppFixture.Token));
        Assert.Contains("versão mais nova", exception.Message, StringComparison.Ordinal);
        Assert.Equal("5", Assert.Single(await QueryAsync("SELECT COUNT(*) FROM LabelTemplates")));
    }

    [Fact]
    public async Task Pasta_de_dados_inacessivel_gera_mensagem_clara()
    {
        var removed = Path.Combine(_app.BaseDirectory, "removida");
        Directory.CreateDirectory(_app.BaseDirectory);
        await File.WriteAllTextAsync(Path.Combine(_app.BaseDirectory, "pasta-de-dados.txt"), removed, AppFixture.Token);

        using var second = new AppFixture(_app.BaseDirectory);
        Assert.True(second.Location.IsMissing);
        var exception = await Assert.ThrowsAsync<DataStoreException>(() => second.Get<StartupUseCase>().ExecuteAsync(AppFixture.Token));
        Assert.Contains(removed, exception.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(removed));

        second.Location.ResetToDefault();
        using var third = new AppFixture(_app.BaseDirectory);
        Assert.False(third.Location.IsMissing);
    }

    private async Task<List<string>> QueryAsync(string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={_app.Location.DatabaseFile};Pooling=False");
        await connection.OpenAsync(AppFixture.Token);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync(AppFixture.Token);
        var values = new List<string>();
        while (await reader.ReadAsync(AppFixture.Token))
        {
            values.Add(reader.GetValue(0).ToString()!);
        }

        return values;
    }
}
