using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Application.Services;
using LabelStudio.Application.UseCases;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Infrastructure.Persistence;
using LabelStudio.Infrastructure.Storage;
using LabelStudio.IntegrationTests.Support;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.IntegrationTests.Persistence;

/// <summary>LabelStudio e StockManager abertos ao mesmo tempo, com a mesma pasta de dados.</summary>
public sealed class SharedDataTests : IDisposable
{
    private readonly AppFixture _app = new();

    private static CancellationToken Token => AppFixture.Token;

    public void Dispose() => _app.Dispose();

    private AppFixture OpenCompanion() => new(_app.BaseDirectory, SingleInstance.StockManager);

    private static Task<StartupReport> StartAsync(AppFixture app) => app.Get<StartupUseCase>().ExecuteAsync(Token);

    [Fact]
    public async Task Abertura_simultanea_cria_um_unico_banco()
    {
        using var companion = OpenCompanion();
        var reports = await Task.WhenAll(StartAsync(_app), StartAsync(companion));
        Assert.Equal([DatabaseStartupState.Ready, DatabaseStartupState.Created], reports.Select(report => report.Database.State).Order());
        Assert.Equal(5, (await _app.Get<ITemplateService>().GetAllAsync(Token)).Count);
    }

    [Fact]
    public async Task Restauracao_espera_o_outro_aplicativo_fechar_e_continua_agendada()
    {
        await StartAsync(_app);
        var maintenance = _app.Get<IDatabaseMaintenance>();
        var backup = Path.Combine(_app.BaseDirectory, "copia.lsbackup");
        await _app.Get<IProductService>().SaveAsync(new Product { Name = "Antes" }, Token);
        await maintenance.BackupAsync(backup, Token);
        await _app.Get<IProductService>().SaveAsync(new Product { Name = "Depois" }, Token);
        await maintenance.ScheduleRestoreAsync(backup, Token);

        using (var companion = OpenCompanion())
        {
            Assert.Equal(DatabaseStartupState.RestorePostponed, (await StartAsync(companion)).Database.State);
            Assert.Equal(2, (await companion.Get<IProductService>().SearchAsync(null, Token)).Count);
        }

        _app.Close();
        using var reopened = OpenCompanion();
        Assert.Equal(DatabaseStartupState.Ready, (await StartAsync(reopened)).Database.State);
        Assert.Equal("Antes", Assert.Single(await reopened.Get<IProductService>().SearchAsync(null, Token)).Name);
    }

    [Fact]
    public async Task Banco_restaurado_volta_a_aceitar_leitura_durante_a_gravacao()
    {
        await StartAsync(_app);
        var backup = Path.Combine(_app.BaseDirectory, "copia.lsbackup");
        await _app.Get<IDatabaseMaintenance>().BackupAsync(backup, Token);
        await _app.Get<IDatabaseMaintenance>().ScheduleRestoreAsync(backup, Token);
        _app.Close();

        using var reopened = new AppFixture(_app.BaseDirectory);
        await StartAsync(reopened);
        await using var context = await reopened.Get<IDbContextFactory<LabelStudioDbContext>>().CreateDbContextAsync(Token);
        Assert.Equal("wal", Assert.Single(await context.Database.SqlQueryRaw<string>("PRAGMA journal_mode").ToListAsync(Token)));
    }

    [Fact]
    public async Task Preferencia_alterada_por_um_nao_e_desfeita_pelo_outro()
    {
        await StartAsync(_app);
        using var companion = OpenCompanion();
        await StartAsync(companion);

        await companion.Get<ISettingsService>().UpdateAsync(settings => settings with { DefaultStoreName = "Loja Central" }, Token);
        await _app.Get<ISettingsService>().UpdateAsync(settings => settings with { Theme = AppTheme.Dark }, Token);

        await _app.Get<ISettingsService>().LoadAsync(Token);
        Assert.Equal(("Loja Central", AppTheme.Dark), (_app.Get<ISettingsService>().Current.DefaultStoreName, _app.Get<ISettingsService>().Current.Theme));
    }

    [Fact]
    public async Task Gravacao_do_outro_aplicativo_e_percebida_uma_vez()
    {
        await StartAsync(_app);
        using var companion = OpenCompanion();
        await StartAsync(companion);
        var monitor = _app.Get<IDataChangeMonitor>();
        await monitor.HasChangedAsync(Token);
        Assert.False(await monitor.HasChangedAsync(Token));

        await companion.Get<IProductService>().SaveAsync(new Product { Name = "Camiseta" }, Token);
        Assert.True(await monitor.HasChangedAsync(Token));
        Assert.False(await monitor.HasChangedAsync(Token));
    }

    [Fact]
    public async Task Cada_aplicativo_escreve_no_proprio_registro_e_conhece_o_outro()
    {
        await StartAsync(_app);
        using var companion = OpenCompanion();
        await StartAsync(companion);
        Assert.Equal(SingleInstance.StockManager, _app.Get<ICompanionApp>().Name);
        Assert.Equal(SingleInstance.LabelStudio, companion.Get<ICompanionApp>().Name);
        Assert.False(companion.Get<ICompanionApp>().IsOpen);

        using var instance = SingleInstance.TryAcquire(SingleInstance.LabelStudio, _app.BaseDirectory);
        Assert.NotNull(instance);
        Assert.True(companion.Get<ICompanionApp>().IsOpen);
    }

    [Fact]
    public async Task Pasta_nao_muda_com_os_dois_aplicativos_abertos()
    {
        await StartAsync(_app);
        using var first = SingleInstance.TryAcquire(SingleInstance.LabelStudio, _app.BaseDirectory);
        using (SingleInstance.TryAcquire(SingleInstance.StockManager, _app.BaseDirectory))
        {
            var target = Path.Combine(_app.BaseDirectory, "Nova");
            var failure = await Assert.ThrowsAsync<DataStoreException>(() => _app.Location.MoveToAsync(target, Token));
            Assert.Contains("Feche o outro programa", failure.Message, StringComparison.Ordinal);
            Assert.False(Directory.Exists(target));
        }
    }

    [Fact]
    public void Chamar_um_aplicativo_aberto_o_avisa_e_um_fechado_nao()
    {
        Directory.CreateDirectory(_app.BaseDirectory);
        Assert.False(SingleInstance.TryCall(SingleInstance.LabelStudio, _app.BaseDirectory));
        using var instance = SingleInstance.TryAcquire(SingleInstance.LabelStudio, _app.BaseDirectory)!;
        using var called = new ManualResetEventSlim();
        instance.OnActivationRequested(called.Set);
        Assert.True(SingleInstance.TryCall(SingleInstance.LabelStudio, _app.BaseDirectory));
        Assert.True(called.Wait(TimeSpan.FromSeconds(5), Token));
    }

    [Fact]
    public async Task Gravacoes_simultaneas_dos_dois_aplicativos_nao_se_perdem()
    {
        await StartAsync(_app);
        using var companion = OpenCompanion();
        await StartAsync(companion);
        AppFixture[] apps = [_app, companion];
        await Parallel.ForEachAsync(Enumerable.Range(1, 60), Token, async (number, cancellation) =>
            Assert.True((await apps[number % 2].Get<IProductService>().SaveAsync(new Product { Name = $"Produto {number}" }, cancellation)).Succeeded));
        Assert.Equal(60, (await _app.Get<IProductService>().SearchAsync(null, Token)).Count);
        SqliteConnection.ClearAllPools();
    }
}
