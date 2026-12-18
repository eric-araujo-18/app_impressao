using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using StockManager.Desktop.Controls;

namespace StockManager.Desktop.ViewModels;

/// <summary>Uma cópia no histórico.</summary>
public sealed record BackupRow(BackupRecord Record)
{
    public string When => SaleText.Moment(Record.CreatedAtUtc);

    public string Kind => Record.Kind.ToDisplayName();

    public string Status => Record.Succeeded ? "Conferida" : "Falhou";

    public BadgeTone Tone => Record.Succeeded ? BadgeTone.Success : BadgeTone.Danger;

    public string Size => Record.Succeeded ? FormatSize(Record.SizeBytes) : string.Empty;

    /// <summary>Nome do arquivo da cópia, ou por que ela falhou.</summary>
    public string Details => Record.Succeeded ? Path.GetFileName(Record.File) : Record.Message;

    /// <summary>Caminho completo, mostrado ao parar o mouse sobre a linha.</summary>
    public string Location => Record.File;

    public static string FormatSize(long bytes) => bytes < 1024 * 1024
        ? $"{Math.Max(1, (int)Math.Ceiling(bytes / 1024.0))} KB"
        : (bytes / 1024.0 / 1024.0).ToString("N1", MeasurementText.Culture) + " MB";

    public override string ToString() => $"{When}, {Kind.ToLowerInvariant()}, {Status.ToLowerInvariant()}: {Details}";
}

/// <summary>
/// Cópias de segurança: fazer uma agora, restaurar, a agenda das automáticas e o histórico. Quem faz cópias vê esta tela; restaurar e mudar a
/// agenda são dos administradores.
/// </summary>
public sealed partial class BackupsViewModel : StorePageViewModel
{
    public static readonly FileFilter BackupFilter = new("Cópia de segurança", IDatabaseMaintenance.BackupExtension);

    /// <summary>Campos gravados pelo botão Salvar da agenda.</summary>
    private static readonly HashSet<string> ScheduleFields = [nameof(Frequency), nameof(ScheduleFolder), nameof(Keep)];

    /// <summary>Sem cópia há mais tempo que isso, a tela avisa.</summary>
    private static readonly TimeSpan StaleAfter = TimeSpan.FromDays(7);

    private readonly IBackupService _backups;
    private readonly IDataLocation _location;
    private readonly AppLifetime _lifetime;
    private readonly TimeProvider _clock;
    private BackupSchedule? _schedule;
    private bool _isLoading;

    public BackupsViewModel(IBackupService backups, IDataLocation location, AppLifetime lifetime, TimeProvider clock, PageServices services)
        : base(services)
    {
        _backups = backups;
        _location = location;
        _lifetime = lifetime;
        _clock = clock;

        // A cópia automática termina fora da linha da interface: a tela se atualiza na dela.
        var dispatcher = Dispatcher.CurrentDispatcher;
        backups.Changed += (_, _) => dispatcher.InvokeAsync(() =>
        {
            if (IsActive)
            {
                Refresh();
            }
        });
    }

    public static IReadOnlyList<Choice<BackupFrequency>> Frequencies { get; } =
    [
        .. new[] { BackupFrequency.Daily, BackupFrequency.Weekly, BackupFrequency.Off }.Select(frequency => new Choice<BackupFrequency>(frequency, frequency.ToDisplayName())),
    ];

    [ObservableProperty]
    public partial IReadOnlyList<BackupRow> Records { get; private set; } = [];

    [ObservableProperty]
    public partial string LastCopyText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string NextCopyText { get; private set; } = string.Empty;

    /// <summary>Aviso quando faz tempo demais desde a última cópia.</summary>
    [ObservableProperty]
    public partial string Warning { get; private set; } = string.Empty;

    /// <summary>Pasta em que as automáticas estão sendo gravadas.</summary>
    [ObservableProperty]
    public partial string Folder { get; private set; } = string.Empty;

    /// <summary>Uma cópia manual em andamento.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    public partial Choice<BackupFrequency> Frequency { get; set; } = Frequencies[0];

    /// <summary>Pasta escolhida para as automáticas; vazia é a pasta padrão, junto dos dados.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScheduleFolderText))]
    [NotifyPropertyChangedFor(nameof(IsCustomFolder))]
    public partial string ScheduleFolder { get; set; } = string.Empty;

    [ObservableProperty]
    public partial decimal? Keep { get; set; }

    public string ScheduleFolderText => IsCustomFolder ? ScheduleFolder : _location.BackupsDirectory;

    public bool IsCustomFolder => ScheduleFolder.Length > 0;

    /// <summary>Há mudanças na agenda ainda não gravadas.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveScheduleCommand))]
    [NotifyCanExecuteChangedFor(nameof(DiscardScheduleCommand))]
    public partial bool HasScheduleChanges { get; private set; }

    /// <summary>Problemas que impediram gravar a agenda.</summary>
    public ObservableCollection<ValidationIssue> ScheduleIssues { get; } = [];

    /// <summary>Só administradores mudam a agenda; os demais a veem.</summary>
    public bool CanEditSchedule => Services.Access.UserHas(AccessRight.ManageSettings);

    public override void Abandon()
    {
        if (_schedule is { } schedule)
        {
            LoadSchedule(schedule);
        }
    }

    /// <summary>Relê a situação e o histórico; a agenda só volta ao que está gravado se não estiver sendo alterada.</summary>
    protected override async Task LoadAsync()
    {
        var overview = await _backups.GetOverviewAsync();
        Records = [.. overview.Records.Select(record => new BackupRow(record))];
        Folder = overview.Folder;
        var now = _clock.GetUtcNow().UtcDateTime;
        LastCopyText = overview.LastSuccess is { } last
            ? $"Última cópia: {SaleText.Moment(last.CreatedAtUtc)}, {last.Kind.ToDisplayName().ToLowerInvariant()}."
            : "Nenhuma cópia foi feita ainda.";
        NextCopyText = overview.NextAutomaticUtc switch
        {
            null => "As cópias automáticas estão desligadas.",
            { } next when next <= now => "A próxima cópia automática será feita nos próximos minutos.",
            { } next => $"Próxima cópia automática: {SaleText.Moment(next)}.",
        };
        Warning = overview.LastSuccess is { } latest && now - latest.CreatedAtUtc <= StaleAfter
            ? string.Empty
            : "Faz mais de uma semana sem nenhuma cópia. Faça uma agora e guarde-a fora deste computador.";
        OnPropertyChanged(nameof(CanEditSchedule));
        _schedule = overview.Schedule;
        if (!HasScheduleChanges)
        {
            LoadSchedule(overview.Schedule);
        }
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPropertyChanged(e);
        if (e.PropertyName is { } name && ScheduleFields.Contains(name))
        {
            HasScheduleChanges |= !_isLoading;
        }
    }

    private bool CanWork() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task CreateAsync()
    {
        if (Services.Files.PickFileToSave("Fazer uma cópia de segurança", _backups.SuggestName(), BackupFilter) is not { } path)
        {
            return;
        }

        IsBusy = true;
        try
        {
            // A cópia lê o banco inteiro: fora da linha da interface, a janela continua respondendo.
            var result = await Task.Run(() => _backups.CreateAsync(path));
            if (result.Succeeded)
            {
                Services.Notifications.ShowSuccess(
                    "Cópia gravada e conferida. Guarde-a também fora deste computador, como em um pendrive.", "Abrir a pasta", () => OpenFolderOf(path));
            }
            else
            {
                Services.Notifications.ShowError(result.ErrorMessage);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task RestoreAsync() => await Services.Guard.RunAsync(AccessRight.RestoreData, "restaurar uma cópia de segurança", async () =>
    {
        if (Services.Files.PickFileToOpen("Restaurar uma cópia de segurança", BackupFilter) is not { } path)
        {
            return;
        }

        var check = await _backups.CheckRestoreAsync(path);
        if (!check.Succeeded)
        {
            Services.Notifications.ShowError(check.ErrorMessage);
            return;
        }

        if (!await Services.Dialogs.ConfirmAsync(
            "Restaurar esta cópia?",
            $"{path}\n\nProdutos, estoque, vendas, clientes, usuários, etiquetas e configurações passam a ser os da cópia, também no LabelStudio. "
                + "Antes da troca, os dados atuais são guardados na pasta \"Cópias de segurança\", para que nada se perca. O StockManager será reiniciado.",
            "Restaurar e reiniciar",
            isDestructive: true))
        {
            return;
        }

        var result = await _backups.ScheduleRestoreAsync(path);
        if (result.Succeeded)
        {
            _lifetime.Restart();
        }
        else
        {
            Services.Notifications.ShowError(result.ErrorMessage);
        }
    });

    [RelayCommand(CanExecute = nameof(HasScheduleChanges))]
    private async Task SaveScheduleAsync()
    {
        ScheduleIssues.Clear();
        var keep = Keep is { } value ? (int)Math.Clamp(value, 0, int.MaxValue) : 0;
        var result = await _backups.SaveScheduleAsync(new BackupSchedule(ScheduleFolder, Frequency.Value, keep));
        if (!result.Succeeded)
        {
            foreach (var issue in result.Issues)
            {
                ScheduleIssues.Add(issue);
            }

            return;
        }

        HasScheduleChanges = false;
        await LoadAsync();
        Services.Notifications.ShowSuccess("Agenda das cópias automáticas gravada.");
    }

    [RelayCommand(CanExecute = nameof(HasScheduleChanges))]
    private void DiscardSchedule() => Abandon();

    [RelayCommand]
    private void ChooseFolder()
    {
        if (Services.Files.PickFolder("Escolher a pasta das cópias automáticas", ScheduleFolderText) is { } folder)
        {
            ScheduleFolder = folder;
        }
    }

    [RelayCommand]
    private void UseDefaultFolder() => ScheduleFolder = string.Empty;

    [RelayCommand]
    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            AppLifetime.OpenPath(Folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Services.Notifications.ShowError("Não foi possível abrir a pasta. Confira se ela existe e se há permissão para usá-la.");
        }
    }

    private static void OpenFolderOf(string file) => AppLifetime.OpenPath(Path.GetDirectoryName(file)!);

    private void LoadSchedule(BackupSchedule schedule)
    {
        _isLoading = true;
        try
        {
            Frequency = Frequencies.FirstOrDefault(choice => choice.Value == schedule.Frequency) ?? Frequencies[0];
            ScheduleFolder = schedule.Folder;
            Keep = schedule.Keep;
            ScheduleIssues.Clear();
            HasScheduleChanges = false;
        }
        finally
        {
            _isLoading = false;
        }
    }
}
