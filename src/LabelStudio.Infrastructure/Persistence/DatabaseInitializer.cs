using System.Globalization;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Domain.Presets;
using LabelStudio.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LabelStudio.Infrastructure.Persistence;

/// <inheritdoc cref="IDatabaseInitializer"/>
/// <remarks>
/// O LabelStudio e o StockManager usam o mesmo banco e chegam aqui pelo mesmo caminho. Só um processo por vez prepara os dados, e o
/// que troca ou altera o arquivo inteiro (restaurar, atualizar, recuperar) só acontece com o outro aplicativo fechado.
/// </remarks>
public sealed class DatabaseInitializer(
    IDataLocation location,
    DataFolderLock folder,
    AppIdentity identity,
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
            using var turn = await folder.EnterOpeningAsync(cancellationToken);
            var result = await PrepareAsync(cancellationToken);
            folder.Use();
            return result;
        }
        catch (Exception exception) when (exception is SqliteException or IOException or UnauthorizedAccessException)
        {
            throw new DataStoreException(
                $"Não foi possível abrir os dados em \"{location.DataDirectory}\". Confira se há espaço em disco e permissão de gravação nessa pasta.",
                exception);
        }
    }

    private static DatabaseStartupState GetState(bool isNew, string? preservedFile, bool isRestorePostponed) =>
        (isNew, preservedFile) switch
        {
            (_, not null) => DatabaseStartupState.Recovered,
            (true, _) => DatabaseStartupState.Created,
            _ => isRestorePostponed ? DatabaseStartupState.RestorePostponed : DatabaseStartupState.Ready,
        };

    private async Task<DatabaseStartupResult> PrepareAsync(CancellationToken cancellationToken)
    {
        using var alone = IsPreviousVersionOpen() ? null : folder.TryUseAlone();
        var isRestorePostponed = alone is null && File.Exists(DatabaseMaintenance.GetScheduledRestoreFile(location));
        string? preservedFile = null;
        if (alone is not null)
        {
            await ApplyScheduledRestoreAsync(cancellationToken);
            preservedFile = await PreserveDamagedDatabaseAsync(cancellationToken);
        }

        var isNew = await MigrateAsync(alone is not null, cancellationToken);
        if (isNew)
        {
            await AddExampleTemplatesAsync(cancellationToken);
        }

        return new DatabaseStartupResult(GetState(isNew, preservedFile, isRestorePostponed), preservedFile);
    }

    /// <summary>O LabelStudio 1.0.0 não registra o uso da pasta, mas pode ser percebido pela instância única.</summary>
    private bool IsPreviousVersionOpen() =>
        identity.Name != SingleInstance.LabelStudio && SingleInstance.IsOpen(SingleInstance.LabelStudio, location.DataDirectory);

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
    private async Task<bool> MigrateAsync(bool isAlone, CancellationToken cancellationToken)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var known = context.Database.GetMigrations().ToList();
        var applied = (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
        if (applied.Except(known).Any())
        {
            throw new DataStoreException(
                "Os dados foram gravados por uma versão mais nova do programa. Instale a versão mais recente do LabelStudio e do StockManager para abri-los; nada foi alterado.");
        }

        if (applied.Count == known.Count)
        {
            if (isAlone)
            {
                await UseWriteAheadLogAsync(context, cancellationToken);
            }

            return false;
        }

        if (applied.Count > 0)
        {
            if (!isAlone)
            {
                throw new DataStoreException(
                    "Os dados precisam ser atualizados para esta versão, o que só pode ser feito com os outros programas fechados. Feche o "
                        + "LabelStudio e o StockManager e abra este programa de novo; nada foi alterado.");
            }

            await PreserveAsync("antes da atualização", cancellationToken);

            // Um encerramento no meio de uma migração deixaria esta trava para sempre. Só um processo por vez chega aqui, portanto
            // ela nunca pertence a outro.
            await context.Database.ExecuteSqlRawAsync("DROP TABLE IF EXISTS \"__EFMigrationsLock\"", cancellationToken);
        }

        await context.Database.MigrateAsync(cancellationToken);
        await UseWriteAheadLogAsync(context, cancellationToken);
        logger.LogInformation("Banco de dados preparado com {Count} migração(ões).", known.Count - applied.Count);
        return applied.Count == 0;
    }

    /// <summary>
    /// Permite ler enquanto o outro aplicativo grava. Um banco novo já nasce assim, mas uma cópia de segurança não: sem isto,
    /// restaurar deixaria os dois aplicativos esperando um pelo outro.
    /// </summary>
    private static async Task UseWriteAheadLogAsync(LabelStudioDbContext context, CancellationToken cancellationToken) =>
        await context.Database.ExecuteSqlRawAsync("PRAGMA journal_mode = WAL", cancellationToken);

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
