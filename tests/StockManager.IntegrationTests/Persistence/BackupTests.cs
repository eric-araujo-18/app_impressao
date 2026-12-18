using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Infrastructure.Storage;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Persistence;

/// <summary>Cópias de segurança manuais e automáticas, limpeza das antigas e restauração.</summary>
public sealed class BackupTests : StoreTest
{
    private IBackupService Backups => App.Get<IBackupService>();

    private string DefaultFolder => App.Location.BackupsDirectory;

    [Fact]
    public async Task Copia_manual_e_conferida_e_registrada()
    {
        await AddProductAsync("Camisa polo", 80m);
        var changes = 0;
        Backups.Changed += (_, _) => changes++;
        var file = Path.Combine(App.BaseDirectory, "Pendrive", Backups.SuggestName());

        var result = await Backups.CreateAsync(file, Token);

        Assert.True(result.Succeeded, result.ErrorMessage);
        Assert.Equal("Loja 2026-12-14 12-00.lsbackup", Path.GetFileName(file));
        Assert.True(File.Exists(file));
        Assert.Equal((BackupKind.Manual, true, new FileInfo(file).Length), (result.Value!.Kind, result.Value.Succeeded, result.Value.SizeBytes));
        var overview = await Backups.GetOverviewAsync(Token);
        Assert.Equal(file, Assert.Single(overview.Records).File);
        Assert.Equal(result.Value.Id, overview.LastSuccess!.Id);
        Assert.Equal(DefaultFolder, overview.Folder);
        Assert.Equal(1, changes);
        Assert.True((await Backups.CheckRestoreAsync(file, Token)).Succeeded);

        // Uma pasta que não pode existir, porque já há um arquivo com o nome dela.
        var blocked = Path.Combine(App.BaseDirectory, "ocupado");
        await File.WriteAllTextAsync(blocked, "não é uma pasta", Token);
        var failed = await Backups.CreateAsync(Path.Combine(blocked, "copia.lsbackup"), Token);
        Assert.Equal("backup.failed", Assert.Single(failed.Issues).Code);
        overview = await Backups.GetOverviewAsync(Token);
        Assert.Equal([false, true], overview.Records.Select(record => record.Succeeded));
        Assert.Equal(result.Value.Id, overview.LastSuccess!.Id);
    }

    [Fact]
    public async Task Automatica_diaria_uma_vez_por_dia_no_horario_local()
    {
        var first = await Backups.RunAutomaticAsync(Token);

        Assert.True(first!.Succeeded, first.ErrorMessage);
        Assert.Equal(Path.Combine(DefaultFolder, "Cópia automática 2026-12-14 12-00-00.lsbackup"), first.Value!.File);
        Assert.Equal(BackupKind.Automatic, first.Value.Kind);
        Assert.Null(await Backups.RunAutomaticAsync(Token));

        // Meia-noite em Brasília são 3h em UTC.
        var midnight = new DateTime(2026, 12, 15, 3, 0, 0, DateTimeKind.Utc);
        Assert.Equal(midnight, (await Backups.GetOverviewAsync(Token)).NextAutomaticUtc);
        Clock.Now = midnight.AddMinutes(-1);
        Assert.Null(await Backups.RunAutomaticAsync(Token));
        Clock.Now = midnight.AddMinutes(30);
        Assert.True((await Backups.RunAutomaticAsync(Token))!.Succeeded);
        Assert.Equal(midnight.AddDays(1), (await Backups.GetOverviewAsync(Token)).NextAutomaticUtc);
    }

    [Fact]
    public async Task Automatica_semanal_ou_desligada()
    {
        Assert.True((await Backups.SaveScheduleAsync(new BackupSchedule(string.Empty, BackupFrequency.Weekly, 4), Token)).Succeeded);
        var first = await Backups.RunAutomaticAsync(Token);
        var week = first!.Value!.CreatedAtUtc.AddDays(7);
        Assert.Equal(week, (await Backups.GetOverviewAsync(Token)).NextAutomaticUtc);
        Clock.Now = week.AddHours(-1);
        Assert.Null(await Backups.RunAutomaticAsync(Token));
        Clock.Now = week;
        Assert.NotNull(await Backups.RunAutomaticAsync(Token));

        Assert.True((await Backups.SaveScheduleAsync(new BackupSchedule(string.Empty, BackupFrequency.Off, 4), Token)).Succeeded);
        Clock.Now = week.AddDays(30);
        Assert.Null((await Backups.GetOverviewAsync(Token)).NextAutomaticUtc);
        Assert.Null(await Backups.RunAutomaticAsync(Token));
    }

    [Fact]
    public async Task So_as_automaticas_mais_recentes_ficam_e_as_manuais_nunca_sao_apagadas()
    {
        Assert.True((await Backups.SaveScheduleAsync(new BackupSchedule(string.Empty, BackupFrequency.Daily, 2), Token)).Succeeded);
        var manual = Path.Combine(DefaultFolder, "Antes da promoção.lsbackup");
        Assert.True((await Backups.CreateAsync(manual, Token)).Succeeded);
        var files = new List<string>();
        for (var day = 0; day < 4; day++)
        {
            var result = await Backups.RunAutomaticAsync(Token);
            Assert.True(result!.Succeeded, result.ErrorMessage);
            files.Add(result.Value!.File);
            Clock.Now = Clock.Now.AddDays(1);
        }

        Assert.Equal([false, false, true, true], files.Select(File.Exists));
        Assert.True(File.Exists(manual));
        var records = (await Backups.GetOverviewAsync(Token)).Records;
        Assert.Equal([files[3], files[2], manual], records.Select(record => record.File));
    }

    [Fact]
    public async Task Falha_da_automatica_fica_no_historico_e_espera_uma_hora()
    {
        var blocked = Path.Combine(App.BaseDirectory, "ocupado");
        await File.WriteAllTextAsync(blocked, "não é uma pasta", Token);
        await ConfigureAsync(store => store with { BackupFolder = Path.Combine(blocked, "Cópias") });

        var failed = await Backups.RunAutomaticAsync(Token);

        Assert.Equal("backup.failed", Assert.Single(failed!.Issues).Code);
        var record = Assert.Single((await Backups.GetOverviewAsync(Token)).Records);
        Assert.False(record.Succeeded);
        Assert.Contains("Não foi possível gravar", record.Message, StringComparison.Ordinal);
        Assert.Equal(Clock.Now.UtcDateTime + BackupService.RetryDelay, (await Backups.GetOverviewAsync(Token)).NextAutomaticUtc);
        Clock.Now = Clock.Now.AddMinutes(59);
        Assert.Null(await Backups.RunAutomaticAsync(Token));

        await ConfigureAsync(store => store with { BackupFolder = string.Empty });
        Clock.Now = Clock.Now.AddMinutes(1);
        Assert.True((await Backups.RunAutomaticAsync(Token))!.Succeeded);
        Assert.Equal([true, false], (await Backups.GetOverviewAsync(Token)).Records.Select(item => item.Succeeded));
    }

    [Fact]
    public async Task Agenda_conferida_antes_de_gravar()
    {
        var blocked = Path.Combine(App.BaseDirectory, "ocupado");
        await File.WriteAllTextAsync(blocked, "não é uma pasta", Token);

        Assert.Equal("backup.keep.range", await RefusedAsync(new BackupSchedule(string.Empty, BackupFrequency.Daily, 0)));
        Assert.Equal("backup.keep.range", await RefusedAsync(new BackupSchedule(string.Empty, BackupFrequency.Daily, StoreSettings.MaxBackupsToKeep + 1)));
        Assert.Equal("backup.frequency", await RefusedAsync(new BackupSchedule(string.Empty, (BackupFrequency)9, 5)));
        Assert.Equal("backup.folder.path", await RefusedAsync(new BackupSchedule("Cópias", BackupFrequency.Daily, 5)));
        Assert.Equal("backup.folder.access", await RefusedAsync(new BackupSchedule(Path.Combine(blocked, "Cópias"), BackupFrequency.Daily, 5)));

        var other = Path.Combine(App.BaseDirectory, "Outra pasta");
        Assert.True((await Backups.SaveScheduleAsync(new BackupSchedule($" {other} ", BackupFrequency.Weekly, 8), Token)).Succeeded);
        var overview = await Backups.GetOverviewAsync(Token);
        Assert.Equal((other, other, BackupFrequency.Weekly, 8), (overview.Folder, overview.Schedule.Folder, overview.Schedule.Frequency, overview.Schedule.Keep));
        Assert.True(Directory.Exists(other));

        // A pasta padrão fica guardada em branco, para acompanhar a pasta de dados.
        Assert.True((await Backups.SaveScheduleAsync(new BackupSchedule(DefaultFolder, BackupFrequency.Daily, 8), Token)).Succeeded);
        Assert.Equal((string.Empty, DefaultFolder), ((await Backups.GetOverviewAsync(Token)).Schedule.Folder, Backups.Folder));
    }

    [Fact]
    public async Task Funcionario_faz_copia_mas_nao_restaura_nem_muda_a_agenda()
    {
        await CreateAccountsAsync();
        var file = Path.Combine(DefaultFolder, Backups.SuggestName());

        Assert.True((await Backups.CreateAsync(file, Token)).Succeeded);
        Assert.Equal(AccessControl.DeniedCode, (await Backups.CheckRestoreAsync(file, Token)).Issues[0].Code);
        Assert.Equal(AccessControl.DeniedCode, (await Backups.ScheduleRestoreAsync(file, Token)).Issues[0].Code);
        Assert.Equal(AccessControl.DeniedCode, (await Backups.SaveScheduleAsync(new BackupSchedule(string.Empty, BackupFrequency.Off, 5), Token)).Issues[0].Code);

        // A automática é da loja, não de quem está usando: é feita com qualquer pessoa conectada.
        Assert.True((await Backups.RunAutomaticAsync(Token))!.Succeeded);
    }

    [Fact]
    public async Task Restauracao_troca_os_dados_na_proxima_abertura_e_guarda_os_atuais()
    {
        await AddProductAsync("Antes da cópia", 10m);
        var file = Path.Combine(App.BaseDirectory, "Pendrive", "Loja.lsbackup");
        Assert.True((await Backups.CreateAsync(file, Token)).Succeeded);
        await AddProductAsync("Depois da cópia", 20m);

        var invalid = Path.Combine(App.BaseDirectory, "Pendrive", "Planilha.lsbackup");
        await File.WriteAllTextAsync(invalid, "Nome;Preço", Token);
        Assert.Equal("backup.restore.invalid", (await Backups.ScheduleRestoreAsync(invalid, Token)).Issues[0].Code);
        Assert.Contains("não é uma cópia de segurança válida", (await Backups.CheckRestoreAsync(invalid, Token)).ErrorMessage, StringComparison.Ordinal);
        using (SingleInstance.TryAcquire(SingleInstance.LabelStudio, App.Location.DataDirectory))
        {
            var refused = await Backups.ScheduleRestoreAsync(file, Token);
            Assert.Equal("backup.restore.companion", refused.Issues[0].Code);
            Assert.StartsWith("Feche o LabelStudio", refused.ErrorMessage, StringComparison.Ordinal);
        }

        Assert.True((await Backups.ScheduleRestoreAsync(file, Token)).Succeeded);
        Assert.Equal(["Antes da cópia", "Depois da cópia"], await GetNamesAsync(App));
        App.Close();

        using var reopened = new AppFixture(App.BaseDirectory, SingleInstance.StockManager, Clock);
        await StartAsync(reopened);
        Assert.Equal(["Antes da cópia"], await GetNamesAsync(reopened));
        var preserved = Assert.Single(Directory.GetFiles(DefaultFolder, "* antes da restauração.lsbackup"));
        Assert.True(await reopened.Get<IDatabaseMaintenance>().IsValidBackupAsync(preserved, Token));
        Assert.True(File.Exists(file));
    }

    private static async Task<List<string>> GetNamesAsync(AppFixture app) =>
        [.. (await app.Get<ICatalogService>().SearchAsync(new CatalogFilter(), PageRequest.All, Token)).Items.Select(family => family.Name).Order()];

    private async Task<string> RefusedAsync(BackupSchedule schedule)
    {
        var result = await Backups.SaveScheduleAsync(schedule, Token);
        Assert.False(result.Succeeded);
        return Assert.Single(result.Issues).Code;
    }
}
