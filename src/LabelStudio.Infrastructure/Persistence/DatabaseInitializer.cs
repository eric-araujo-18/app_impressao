using System.Globalization;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Domain.Presets;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LabelStudio.Infrastructure.Persistence;

/// <inheritdoc cref="IDatabaseInitializer"/>
public sealed class DatabaseInitializer(
    IDataLocation location,
    IDatabaseMaintenance maintenance,
    ILabelTemplateRepository templates,
    IDbContextFactory<LabelStudioDbContext> contexts,
    TimeProvider clock,
    ILogger<DatabaseInitializer> logger) : IDatabaseInitializer
{
    public async Task<DatabaseStartupResult> InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (location.IsMissing)
        {
            throw new DataStoreException(
                $"A pasta de dados \"{location.DataDirectory}\" não foi encontrada. Se ela fica em uma unidade externa, conecte-a e abra o aplicativo novamente.");
        }

        try
        {
            Directory.CreateDirectory(location.DataDirectory);
            await ApplyScheduledRestoreAsync(cancellationToken);
            var preservedFile = await PreserveDamagedDatabaseAsync(cancellationToken);
            var isNew = await MigrateAsync(cancellationToken);
            if (isNew)
            {
                await AddExampleTemplatesAsync(cancellationToken);
            }

            return new DatabaseStartupResult(GetState(isNew, preservedFile), preservedFile);
        }
        catch (Exception exception) when (exception is SqliteException or IOException or UnauthorizedAccessException)
        {
            throw new DataStoreException(
                $"Não foi possível abrir os dados em \"{location.DataDirectory}\". Confira se há espaço em disco e permissão de gravação nessa pasta.",
                exception);
        }
    }

    private static DatabaseStartupState GetState(bool isNew, string? preservedFile) => (isNew, preservedFile) switch
    {
        (_, not null) => DatabaseStartupState.Recovered,
        (true, _) => DatabaseStartupState.Created,
        _ => DatabaseStartupState.Ready,
    };

    private async Task ApplyScheduledRestoreAsync(CancellationToken cancellationToken)
    {
        var backup = DatabaseMaintenance.GetScheduledRestoreFile(location);
        if (!File.Exists(backup))
        {
            return;
        }

        if (!await maintenance.IsValidBackupAsync(backup, cancellationToken))
        {
            logger.LogWarning("A restauração agendada foi ignorada porque o arquivo não é válido.");
            DatabaseFile.Delete(backup);
            return;
        }

        if (File.Exists(location.DatabaseFile))
        {
            await PreserveAsync("antes da restauração", cancellationToken);
            DatabaseFile.Delete(location.DatabaseFile);
        }

        File.Move(backup, location.DatabaseFile);
        logger.LogInformation("Cópia de segurança restaurada.");
    }

    /// <summary>Guarda um banco danificado em outro arquivo, para que o aplicativo possa abrir sem apagar nada.</summary>
    private async Task<string?> PreserveDamagedDatabaseAsync(CancellationToken cancellationToken)
    {
        var file = location.DatabaseFile;
        if (!File.Exists(file) || await DatabaseFile.IsHealthyAsync(file, cancellationToken))
        {
            return null;
        }

        var preserved = GetBackupFile("danificado");
        DatabaseFile.Move(file, preserved);
        logger.LogError("O banco de dados estava danificado e foi preservado em {File}.", preserved);
        return preserved;
    }

    /// <returns>Verdadeiro quando o banco acabou de ser criado.</returns>
    private async Task<bool> MigrateAsync(CancellationToken cancellationToken)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var known = context.Database.GetMigrations().ToList();
        var applied = (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
        if (applied.Except(known).Any())
        {
            throw new DataStoreException(
                "Os dados foram gravados por uma versão mais nova do LabelStudio. Instale a versão mais recente para abri-los; nada foi alterado.");
        }

        if (applied.Count == known.Count)
        {
            return false;
        }

        if (applied.Count > 0)
        {
            await PreserveAsync("antes da atualização", cancellationToken);

            // Um encerramento no meio de uma migração deixaria esta trava para sempre. Como só há uma instância do
            // aplicativo por pasta de dados, ela nunca pertence a outro processo.
            await context.Database.ExecuteSqlRawAsync("DROP TABLE IF EXISTS \"__EFMigrationsLock\"", cancellationToken);
        }

        await context.Database.MigrateAsync(cancellationToken);
        logger.LogInformation("Banco de dados preparado com {Count} migração(ões).", known.Count - applied.Count);
        return applied.Count == 0;
    }

    private async Task AddExampleTemplatesAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var template in DefaultTemplates.Create())
        {
            template.CreatedAtUtc = now;
            template.UpdatedAtUtc = now;
            await templates.SaveAsync(template, cancellationToken);
        }
    }

    private Task PreserveAsync(string reason, CancellationToken cancellationToken) =>
        DatabaseFile.CopyAsync(location.DatabaseFile, GetBackupFile(reason), cancellationToken);

    private string GetBackupFile(string reason)
    {
        var moment = clock.GetLocalNow().ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture);
        return Path.Combine(location.BackupsDirectory, $"{moment} {reason}{IDatabaseMaintenance.BackupExtension}");
    }
}
