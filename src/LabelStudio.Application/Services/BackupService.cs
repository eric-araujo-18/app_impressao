using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace LabelStudio.Application.Services;

/// <summary>Quando e onde as cópias automáticas são feitas.</summary>
/// <param name="Folder">Pasta escolhida; vazia usa a pasta "Cópias de segurança" dos dados.</param>
/// <param name="Frequency">De quanto em quanto tempo.</param>
/// <param name="Keep">Quantas cópias automáticas guardar; as mais antigas são apagadas.</param>
public sealed record BackupSchedule(string Folder, BackupFrequency Frequency, int Keep);

/// <summary>Situação das cópias de segurança.</summary>
/// <param name="Records">As mais recentes, inclusive as que falharam.</param>
/// <param name="LastSuccess">Última cópia gravada e conferida, manual ou automática.</param>
/// <param name="NextAutomaticUtc">Quando a próxima automática será feita; nulo quando elas estão desligadas.</param>
/// <param name="Schedule">Como as automáticas estão configuradas.</param>
/// <param name="Folder">Pasta em que as automáticas são gravadas.</param>
public sealed record BackupOverview(
    IReadOnlyList<BackupRecord> Records, BackupRecord? LastSuccess, DateTime? NextAutomaticUtc, BackupSchedule Schedule, string Folder);

/// <summary>
/// Cópias de segurança manuais e automáticas e restauração. Cada cópia tem tudo, porque é o próprio banco: produtos, estoque, vendas,
/// clientes, fotos, logotipo, modelos de etiqueta e configurações. Toda cópia é conferida depois de gravada.
/// </summary>
public interface IBackupService
{
    /// <summary>Uma cópia nova foi gravada, ou uma falhou.</summary>
    event EventHandler? Changed;

    /// <summary>Pasta em que as cópias automáticas são gravadas.</summary>
    string Folder { get; }

    Task<BackupOverview> GetOverviewAsync(CancellationToken cancellationToken = default);

    /// <summary>Nome sugerido para uma cópia manual.</summary>
    string SuggestName();

    /// <summary>Grava uma cópia no arquivo escolhido e confere.</summary>
    Task<OperationResult<BackupRecord>> CreateAsync(string file, CancellationToken cancellationToken = default);

    /// <summary>Faz a cópia automática se ela estiver na hora.</summary>
    /// <returns>Nulo quando não era hora.</returns>
    Task<OperationResult<BackupRecord>?> RunAutomaticAsync(CancellationToken cancellationToken = default);

    Task<OperationResult> SaveScheduleAsync(BackupSchedule schedule, CancellationToken cancellationToken = default);

    /// <summary>Confere se a cópia pode ser restaurada agora, sem alterar nada.</summary>
    Task<OperationResult> CheckRestoreAsync(string file, CancellationToken cancellationToken = default);

    /// <summary>Agenda a restauração para a próxima abertura; antes da troca, os dados atuais são guardados.</summary>
    Task<OperationResult> ScheduleRestoreAsync(string file, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IBackupService"/>
public sealed class BackupService(
    IDatabaseMaintenance maintenance,
    IBackupRepository records,
    IDataLocation location,
    ISettingsService settings,
    ICompanionApp companion,
    AccessControl access,
    TimeProvider clock,
    ILogger<BackupService> logger) : IBackupService
{
    /// <summary>Quantas cópias aparecem no histórico.</summary>
    public const int HistorySize = 30;

    /// <summary>Depois de uma falha, a automática espera este tempo para tentar de novo.</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromHours(1);

    /// <summary>Falhas das automáticas guardadas no histórico.</summary>
    private const int FailuresToKeep = 20;

    /// <summary>1 enquanto uma cópia automática está sendo feita, para que não comecem duas.</summary>
    private int _isRunning;

    public event EventHandler? Changed;

    public string Folder => settings.Current.Store.BackupFolder is { Length: > 0 } folder ? folder : location.BackupsDirectory;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<BackupOverview> GetOverviewAsync(CancellationToken cancellationToken = default)
    {
        var store = settings.Current.Store;
        var recent = await records.GetRecentAsync(HistorySize, cancellationToken);
        var lastManual = await records.FindLastAsync(BackupKind.Manual, succeeded: true, cancellationToken);
        var lastAutomatic = await records.FindLastAsync(BackupKind.Automatic, succeeded: true, cancellationToken);
        var lastSuccess = new[] { lastManual, lastAutomatic }.OfType<BackupRecord>().MaxBy(record => record.CreatedAtUtc);
        return new BackupOverview(
            recent,
            lastSuccess,
            await GetNextAutomaticAsync(cancellationToken),
            new BackupSchedule(store.BackupFolder, store.BackupFrequency, store.BackupsToKeep),
            Folder);
    }

    public string SuggestName() => $"Loja {clock.GetLocalNow():yyyy-MM-dd HH-mm}{IDatabaseMaintenance.BackupExtension}";

    public async Task<OperationResult<BackupRecord>> CreateAsync(string file, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        if (await access.DemandAsync(AccessRight.MakeBackups, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<BackupRecord>(denied.Issues);
        }

        return await WriteAsync(file, BackupKind.Manual, cancellationToken);
    }

    public async Task<OperationResult<BackupRecord>?> RunAutomaticAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.CompareExchange(ref _isRunning, 1, 0) != 0)
        {
            return null;
        }

        try
        {
            if (await GetNextAutomaticAsync(cancellationToken) is not { } next || next > Now)
            {
                return null;
            }

            var folder = Folder;
            var file = Path.Combine(folder, $"Cópia automática {clock.GetLocalNow():yyyy-MM-dd HH-mm-ss}{IDatabaseMaintenance.BackupExtension}");
            var result = await WriteAsync(file, BackupKind.Automatic, cancellationToken);
            await PruneAsync(cancellationToken);
            return result;
        }
        finally
        {
            Volatile.Write(ref _isRunning, 0);
        }
    }

    public async Task<OperationResult> SaveScheduleAsync(BackupSchedule schedule, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        if (await access.DemandAsync(AccessRight.ManageSettings, cancellationToken) is { Succeeded: false } denied)
        {
            return denied;
        }

        var issues = new List<ValidationIssue>();
        if (schedule.Keep is < 1 or > StoreSettings.MaxBackupsToKeep)
        {
            issues.Add(ValidationIssue.Error("backup.keep.range", $"Guarde de 1 a {StoreSettings.MaxBackupsToKeep} cópias automáticas."));
        }

        if (!Enum.IsDefined(schedule.Frequency))
        {
            issues.Add(ValidationIssue.Error("backup.frequency", "Escolha de quanto em quanto tempo fazer a cópia automática."));
        }

        var folder = schedule.Folder.Trim();
        if (folder.Length > 0 && CheckFolder(folder) is { } problem)
        {
            issues.Add(problem);
        }

        if (issues.Count > 0)
        {
            return OperationResult.Failure(issues);
        }

        // A pasta padrão fica em branco: assim ela acompanha a pasta de dados se esta mudar.
        var isDefault = folder.Length == 0 || string.Equals(Path.GetFullPath(folder), Path.GetFullPath(location.BackupsDirectory), StringComparison.OrdinalIgnoreCase);
        await settings.UpdateAsync(
            current => current with
            {
                Store = current.Store with
                {
                    BackupFolder = isDefault ? string.Empty : Path.GetFullPath(folder),
                    BackupFrequency = schedule.Frequency,
                    BackupsToKeep = schedule.Keep,
                },
            },
            cancellationToken);
        Changed?.Invoke(this, EventArgs.Empty);
        return OperationResult.Success;
    }

    public async Task<OperationResult> CheckRestoreAsync(string file, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        if (await access.DemandAsync(AccessRight.RestoreData, cancellationToken) is { Succeeded: false } denied)
        {
            return denied;
        }

        if (companion.IsOpen)
        {
            return OperationResult.Failure(
                "backup.restore.companion",
                $"Feche o {companion.Name} antes de restaurar: os dois usam os mesmos dados, e a troca só pode ser feita com um deles aberto.");
        }

        return await maintenance.IsValidBackupAsync(file, cancellationToken)
            ? OperationResult.Success
            : OperationResult.Failure(
                "backup.restore.invalid",
                "Este arquivo não é uma cópia de segurança válida, ou foi feito por uma versão mais nova do aplicativo. Nada foi alterado.");
    }

    public async Task<OperationResult> ScheduleRestoreAsync(string file, CancellationToken cancellationToken = default)
    {
        if (await CheckRestoreAsync(file, cancellationToken) is { Succeeded: false } refused)
        {
            return refused;
        }

        try
        {
            await maintenance.ScheduleRestoreAsync(file, cancellationToken);
            logger.LogInformation("Restauração agendada a partir de {File}.", file);
            return OperationResult.Success;
        }
        catch (DataStoreException exception)
        {
            return OperationResult.Failure("backup.restore.failed", exception.Message);
        }
    }

    /// <summary>
    /// Diária: a primeira do dia, no horário local. Semanal: sete dias depois da última. Sem nenhuma ainda: agora. Depois de uma falha, a
    /// próxima tentativa espera <see cref="RetryDelay"/>.
    /// </summary>
    private async Task<DateTime?> GetNextAutomaticAsync(CancellationToken cancellationToken)
    {
        var frequency = settings.Current.Store.BackupFrequency;
        if (frequency == BackupFrequency.Off)
        {
            return null;
        }

        var last = await records.FindLastAsync(BackupKind.Automatic, succeeded: true, cancellationToken);
        var failure = await records.FindLastAsync(BackupKind.Automatic, succeeded: false, cancellationToken);
        var next = last is null ? Now
            : frequency == BackupFrequency.Weekly ? last.CreatedAtUtc.AddDays(7)
            : NextLocalDay(last.CreatedAtUtc);
        return failure is not null && failure.CreatedAtUtc > (last?.CreatedAtUtc ?? DateTime.MinValue) && failure.CreatedAtUtc + RetryDelay > next
            ? failure.CreatedAtUtc + RetryDelay
            : next;
    }

    /// <summary>Meia-noite do dia seguinte, no horário local, em UTC.</summary>
    private DateTime NextLocalDay(DateTime utc)
    {
        var zone = clock.LocalTimeZone;
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone)).AddDays(1);
        return new DateRange(day, day).GetStartUtc(zone)!.Value;
    }

    private static ValidationIssue? CheckFolder(string folder)
    {
        if (!Path.IsPathFullyQualified(folder))
        {
            return ValidationIssue.Error("backup.folder.path", "Escolha uma pasta completa, como D:\\Cópias.");
        }

        try
        {
            Directory.CreateDirectory(folder);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return ValidationIssue.Error("backup.folder.access", "Não foi possível usar esta pasta. Confira se ela existe e se há permissão para gravar nela.");
        }
    }

    private async Task<OperationResult<BackupRecord>> WriteAsync(string file, BackupKind kind, CancellationToken cancellationToken)
    {
        var record = new BackupRecord { CreatedAtUtc = Now, Kind = kind, File = Path.GetFullPath(file) };
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(record.File)!);
            await maintenance.BackupAsync(record.File, cancellationToken);
            if (!await maintenance.IsValidBackupAsync(record.File, cancellationToken))
            {
                TryDelete(record.File);
                throw new DataStoreException("A cópia gravada não passou na conferência e foi apagada. Tente de novo ou escolha outra pasta.");
            }

            record.SizeBytes = new FileInfo(record.File).Length;
            record.Succeeded = true;
        }
        catch (Exception exception) when (exception is DataStoreException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            logger.LogWarning(exception, "Falha ao gravar a cópia de segurança {File}.", record.File);
            record.Message = exception is DataStoreException
                ? exception.Message
                : $"Não foi possível gravar em {Path.GetDirectoryName(record.File)}. Confira se a pasta existe, se há espaço e permissão.";
        }

        await records.AddAsync(record, cancellationToken);
        Changed?.Invoke(this, EventArgs.Empty);
        return record.Succeeded
            ? Operation.Success(record)
            : Operation.Failure<BackupRecord>("backup.failed", record.Message);
    }

    /// <summary>
    /// Apaga as cópias automáticas além das que a loja quer guardar, só as que este aplicativo gravou e registrou. As manuais nunca são
    /// apagadas. Das falhas, ficam no histórico só as mais recentes.
    /// </summary>
    private async Task PruneAsync(CancellationToken cancellationToken)
    {
        var keep = settings.Current.Store.BackupsToKeep;
        var automatic = await records.GetAllAsync(BackupKind.Automatic, cancellationToken);
        var removed = new List<int>();
        var kept = 0;
        foreach (var record in automatic.Where(record => record.Succeeded))
        {
            if (kept < keep)
            {
                kept += File.Exists(record.File) ? 1 : 0;
                continue;
            }

            if (record.File.EndsWith(IDatabaseMaintenance.BackupExtension, StringComparison.OrdinalIgnoreCase) && TryDelete(record.File))
            {
                removed.Add(record.Id);
            }
        }

        removed.AddRange(automatic.Where(record => !record.Succeeded).Skip(FailuresToKeep).Select(record => record.Id));
        if (removed.Count > 0)
        {
            await records.RemoveAsync(removed, cancellationToken);
        }
    }

    private bool TryDelete(string file)
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Não foi possível apagar a cópia antiga {File}.", file);
            return false;
        }
    }
}
