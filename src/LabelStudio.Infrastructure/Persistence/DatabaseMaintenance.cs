using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Storage;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Persistence;

/// <inheritdoc cref="IDatabaseMaintenance"/>
public sealed class DatabaseMaintenance(IDataLocation location, IDbContextFactory<LabelStudioDbContext> contexts)
    : IDatabaseMaintenance
{
    public const string BackupExtension = ".lsbackup";

    private const string ScheduledRestoreName = "restaurar-ao-abrir" + BackupExtension;

    internal static string GetScheduledRestoreFile(IDataLocation location) =>
        Path.Combine(location.DataDirectory, ScheduledRestoreName);

    public async Task BackupAsync(string destinationFile, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationFile);
        try
        {
            await DatabaseFile.CopyAsync(location.DatabaseFile, destinationFile, cancellationToken);
        }
        catch (Exception exception) when (exception is SqliteException or IOException or UnauthorizedAccessException)
        {
            throw new DataStoreException("Não foi possível gravar a cópia de segurança. Confira se há espaço e permissão na pasta escolhida.", exception);
        }
    }

    public async Task<bool> IsValidBackupAsync(string file, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(file))
        {
            return false;
        }

        try
        {
            if (!await DatabaseFile.IsHealthyAsync(file, cancellationToken))
            {
                return false;
            }

            // Uma cópia feita por uma versão mais nova teria tabelas que esta versão não conhece.
            var applied = await DatabaseFile.GetAppliedMigrationsAsync(file, cancellationToken);
            await using var context = await contexts.CreateDbContextAsync(cancellationToken);
            return applied.Count > 0 && applied.All(context.Database.GetMigrations().Contains);
        }
        catch (Exception exception) when (exception is SqliteException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public async Task ScheduleRestoreAsync(string backupFile, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(backupFile);
        try
        {
            await DatabaseFile.CopyAsync(backupFile, GetScheduledRestoreFile(location), cancellationToken);
        }
        catch (Exception exception) when (exception is SqliteException or IOException or UnauthorizedAccessException)
        {
            throw new DataStoreException("Não foi possível ler a cópia de segurança.", exception);
        }
    }
}
