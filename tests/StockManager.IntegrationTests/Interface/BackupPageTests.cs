using LabelStudio.Application.Services;
using LabelStudio.Domain.Enums;
using StockManager.Desktop.ViewModels;
using StockManager.IntegrationTests.Support;

namespace StockManager.IntegrationTests.Interface;

/// <summary>Tela de cópias de segurança: cópia manual, agenda, cópia automática e restauração.</summary>
[Collection(InterfaceGroup.Name)]
public sealed class BackupPageTests(StoreHost host)
{
    [Fact]
    public Task Administrador_faz_copias_agenda_as_automaticas_e_restaura_com_confirmacao() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        await app.GoToAsync(StorePage.Backups);
        var page = Assert.IsType<BackupsViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => page.LastCopyText.Length > 0, "mostrar a situação");
        Assert.Equal(("Nenhuma cópia foi feita ainda.", "As cópias automáticas estão desligadas."), (page.LastCopyText, page.NextCopyText));
        Assert.StartsWith("Faz mais de uma semana sem nenhuma cópia", page.Warning, StringComparison.Ordinal);
        Assert.True(page.CanEditSchedule);
        app.AssertAccessible();

        var file = Path.Combine(app.Location.DataDirectory, "Pendrive", "Loja.lsbackup");
        app.Desk.NextPath = file;
        page.CreateCommand.Execute(null);
        await app.NotificationAsync("Cópia gravada e conferida.");
        await app.WaitForAsync(() => page.Records.Count == 1, "mostrar a cópia no histórico");
        Assert.True(File.Exists(file));
        Assert.Equal($"Última cópia: {SaleText.Moment(app.Clock.Now.UtcDateTime)}, manual.", page.LastCopyText);
        Assert.Equal(("Manual", "Conferida", "Loja.lsbackup", file), (page.Records[0].Kind, page.Records[0].Status, page.Records[0].Details, page.Records[0].Location));
        Assert.Empty(page.Warning);
        app.AssertAccessible();

        // A agenda é conferida antes de gravar.
        page.Frequency = BackupsViewModel.Frequencies.Single(choice => choice.Value == BackupFrequency.Weekly);
        page.Keep = 0;
        Assert.True(page.HasScheduleChanges);
        page.SaveScheduleCommand.Execute(null);
        await app.WaitForAsync(() => page.ScheduleIssues.Count > 0, "recusar a quantidade");
        Assert.Equal("backup.keep.range", Assert.Single(page.ScheduleIssues).Code);
        page.Keep = 4;
        page.SaveScheduleCommand.Execute(null);
        await app.NotificationAsync("Agenda das cópias automáticas gravada.");
        Assert.False(page.HasScheduleChanges);
        var store = app.Get<ISettingsService>().Current.Store;
        Assert.Equal((BackupFrequency.Weekly, 4), (store.BackupFrequency, store.BackupsToKeep));
        Assert.Equal("A próxima cópia automática será feita nos próximos minutos.", page.NextCopyText);

        // A automática espera um minuto depois de abrir e aparece no histórico sozinha.
        app.Shell.Tick();
        await app.IdleAsync();
        Assert.Single(page.Records);
        app.Clock.Now = app.Clock.Now.Add(ShellViewModel.AutomaticBackupDelay);
        app.Shell.Tick();
        await app.WaitForAsync(() => page.Records.Count == 2, "fazer a cópia automática");
        Assert.Equal(("Automática", "Conferida"), (page.Records[0].Kind, page.Records[0].Status));
        Assert.StartsWith(Path.Combine(app.Location.BackupsDirectory, "Cópia automática "), page.Records[0].Location, StringComparison.Ordinal);

        // Com o LabelStudio aberto, a restauração é recusada; sem ele, pede confirmação antes de reiniciar.
        app.Desk.IsOpen = true;
        page.RestoreCommand.Execute(null);
        await app.NotificationAsync("Feche o LabelStudio antes de restaurar");
        app.Desk.IsOpen = false;
        page.RestoreCommand.Execute(null);
        await app.AnswerAsync(false);
        Assert.False(File.Exists(Path.Combine(app.Location.DataDirectory, "restaurar-ao-abrir.lsbackup")));
        Assert.False(app.Get<AppLifetime>().IsRestartRequested);
    });

    [Fact]
    public Task Funcionario_faz_copias_mas_nao_muda_a_agenda_nem_restaura_sem_autorizacao() => host.RunAsync(async app =>
    {
        await app.CreateAdministratorAsync();
        var users = app.Get<IUserService>();
        Assert.True((await users.SaveAsync(new() { Name = "Davi", Login = "davi" }, RunningStore.EmployeePassword, RunningStore.EmployeePassword)).Succeeded);
        app.Shell.SignOutCommand.Execute(null);
        await app.SignInAsync("davi", RunningStore.EmployeePassword);
        await app.GoToAsync(StorePage.Backups);
        var page = Assert.IsType<BackupsViewModel>(app.Shell.CurrentPage);
        await app.WaitForAsync(() => page.LastCopyText.Length > 0, "mostrar a situação");
        Assert.False(page.CanEditSchedule);
        app.AssertAccessible();

        app.Desk.NextPath = Path.Combine(app.Location.DataDirectory, "Pendrive", "Loja");
        page.CreateCommand.Execute(null);
        await app.NotificationAsync("Cópia gravada e conferida.");

        page.RestoreCommand.Execute(null);
        var authorization = await app.DialogAsync<AuthorizationDialogViewModel>();
        Assert.Contains("restaurar uma cópia de segurança", authorization.Message, StringComparison.Ordinal);
        authorization.CancelCommand.Execute(null);
        await app.DialogsClosedAsync();
        Assert.False(File.Exists(Path.Combine(app.Location.DataDirectory, "restaurar-ao-abrir.lsbackup")));
    });
}
