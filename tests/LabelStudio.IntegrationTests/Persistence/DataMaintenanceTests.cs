using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Application.UseCases;
using LabelStudio.Domain.Entities;
using LabelStudio.IntegrationTests.Support;
using Microsoft.Extensions.Logging;

namespace LabelStudio.IntegrationTests.Persistence;

/// <summary>Cópia de segurança, restauração, mudança de pasta e registro em arquivo.</summary>
public sealed class DataMaintenanceTests : IAsyncLifetime
{
    private readonly AppFixture _app = new();

    private static CancellationToken Token => AppFixture.Token;

    private string BackupFile => Path.Combine(_app.BaseDirectory, "copia.lsbackup");

    public async ValueTask InitializeAsync() => await _app.Get<StartupUseCase>().ExecuteAsync(Token);

    public ValueTask DisposeAsync()
    {
        _app.Dispose();
        return ValueTask.CompletedTask;
    }

    private static Task AddProductAsync(AppFixture app, string name) =>
        app.Get<IProductService>().SaveAsync(new Product { Name = name }, Token);

    private static async Task<IEnumerable<string>> GetProductNamesAsync(AppFixture app) =>
        (await app.Get<IProductService>().SearchAsync(null, Token)).Select(product => product.Name);

    [Fact]
    public async Task Restaurar_volta_aos_dados_da_copia_e_guarda_os_atuais()
    {
        var maintenance = _app.Get<IDatabaseMaintenance>();
        await AddProductAsync(_app, "Antes da cópia");
        await maintenance.BackupAsync(BackupFile, Token);
        await AddProductAsync(_app, "Depois da cópia");

        Assert.True(await maintenance.IsValidBackupAsync(BackupFile, Token));
        await maintenance.ScheduleRestoreAsync(BackupFile, Token);

        // Nada muda enquanto o aplicativo está aberto.
        Assert.Equal(2, (await GetProductNamesAsync(_app)).Count());
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        using var reopened = new AppFixture(_app.BaseDirectory);
        var report = await reopened.Get<StartupUseCase>().ExecuteAsync(Token);
        Assert.Equal(DatabaseStartupState.Ready, report.Database.State);
        Assert.Equal(["Antes da cópia"], await GetProductNamesAsync(reopened));

        var previous = Assert.Single(Directory.GetFiles(_app.Location.BackupsDirectory));
        Assert.True(await reopened.Get<IDatabaseMaintenance>().IsValidBackupAsync(previous, Token));
    }

    [Fact]
    public async Task Copia_de_seguranca_e_um_arquivo_unico_e_pode_ser_sobrescrita()
    {
        var maintenance = _app.Get<IDatabaseMaintenance>();
        await maintenance.BackupAsync(BackupFile, Token);
        await maintenance.BackupAsync(BackupFile, Token);
        Assert.Equal([BackupFile], Directory.GetFiles(_app.BaseDirectory, "copia*"));
    }

    [Fact]
    public async Task Arquivos_que_nao_sao_copias_do_aplicativo_sao_recusados()
    {
        var maintenance = _app.Get<IDatabaseMaintenance>();
        await File.WriteAllTextAsync(BackupFile, "isto não é um banco de dados", Token);
        Assert.False(await maintenance.IsValidBackupAsync(BackupFile, Token));
        Assert.False(await maintenance.IsValidBackupAsync(BackupFile + ".ausente", Token));
    }

    [Fact]
    public async Task Mudar_a_pasta_leva_os_dados_e_mantem_os_originais()
    {
        await AddProductAsync(_app, "Camiseta");
        var target = Path.Combine(_app.BaseDirectory, "Nova pasta");
        Assert.False(_app.Location.ContainsData(target));
        await _app.Location.MoveToAsync(target, Token);

        using var reopened = new AppFixture(_app.BaseDirectory);
        await reopened.Get<StartupUseCase>().ExecuteAsync(Token);
        Assert.Equal(target, reopened.Location.DataDirectory);
        Assert.Equal(["Camiseta"], await GetProductNamesAsync(reopened));
        Assert.True(File.Exists(_app.Location.DatabaseFile));

        // Voltar à pasta padrão usa os dados que já estão nela.
        await AddProductAsync(reopened, "Calça");
        await reopened.Location.MoveToAsync(reopened.Location.DefaultDirectory, Token);
        using var restored = new AppFixture(_app.BaseDirectory);
        await restored.Get<StartupUseCase>().ExecuteAsync(Token);
        Assert.Equal(_app.BaseDirectory, restored.Location.DataDirectory);
        Assert.Equal(["Camiseta"], await GetProductNamesAsync(restored));
    }

    [Theory]
    [InlineData(@"\\servidor\pasta")]
    public async Task Pasta_de_rede_e_recusada(string directory) =>
        await Assert.ThrowsAsync<DataStoreException>(() => _app.Location.MoveToAsync(directory, Token));

    [Fact]
    public async Task Mesma_pasta_e_recusada() =>
        await Assert.ThrowsAsync<DataStoreException>(() => _app.Location.MoveToAsync(_app.Location.DataDirectory, Token));

    [Fact]
    public async Task Erros_ficam_registrados_em_arquivo_com_o_detalhe_tecnico()
    {
        var logger = _app.Get<ILogger<DataMaintenanceTests>>();
        logger.LogError(new InvalidOperationException("detalhe técnico"), "Falha de exemplo em {Place}.", "teste");

        var file = Assert.Single(Directory.GetFiles(_app.Location.LogsDirectory));
        await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var text = await new StreamReader(stream).ReadToEndAsync(Token);
        Assert.Contains("[ERRO] DataMaintenanceTests: Falha de exemplo em teste.", text, StringComparison.Ordinal);
        Assert.Contains("detalhe técnico", text, StringComparison.Ordinal);
    }
}
