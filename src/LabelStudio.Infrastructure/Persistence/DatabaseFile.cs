using Microsoft.Data.Sqlite;

namespace LabelStudio.Infrastructure.Persistence;

/// <summary>Operações sobre o arquivo do banco, sem o EF Core e sem manter conexões abertas.</summary>
internal static class DatabaseFile
{
    private const int CorruptError = 11;
    private const int NotADatabaseError = 26;
    private const string MigrationsTable = "__EFMigrationsHistory";

    private static readonly string[] CompanionSuffixes = ["", "-wal", "-shm"];

    /// <summary>Falso somente quando o arquivo está danificado; arquivo em uso ou sem permissão continua sendo uma exceção.</summary>
    public static async Task<bool> IsHealthyAsync(string file, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await OpenAsync(file, SqliteOpenMode.ReadWrite, cancellationToken);
            return await ReadTextAsync(connection, "PRAGMA quick_check(1)", cancellationToken) == "ok";
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode is CorruptError or NotADatabaseError)
        {
            return false;
        }
    }

    /// <summary>Migrações aplicadas a um arquivo; vazio quando ele não é um banco do LabelStudio.</summary>
    public static async Task<IReadOnlyList<string>> GetAppliedMigrationsAsync(string file, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(file, SqliteOpenMode.ReadOnly, cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name";
        command.Parameters.AddWithValue("$name", MigrationsTable);
        if (await command.ExecuteScalarAsync(cancellationToken) is not > 0L)
        {
            return [];
        }

        command.CommandText = $"SELECT MigrationId FROM {MigrationsTable} ORDER BY MigrationId";
        command.Parameters.Clear();
        var migrations = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            migrations.Add(reader.GetString(0));
        }

        return migrations;
    }

    /// <summary>Grava uma cópia consistente, mesmo com o banco em uso. O destino só é substituído quando a cópia termina.</summary>
    public static async Task CopyAsync(string source, string destination, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination))!);
        var partial = destination + ".tmp";
        File.Delete(partial);
        try
        {
            await using (var connection = await OpenAsync(source, SqliteOpenMode.ReadWrite, cancellationToken))
            {
                await using var command = connection.CreateCommand();
                command.CommandText = "VACUUM INTO $file";
                command.Parameters.AddWithValue("$file", partial);
                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            File.Move(partial, destination, overwrite: true);
        }
        finally
        {
            File.Delete(partial);
        }
    }

    /// <summary>Move o banco e seus arquivos auxiliares, usado quando ele não pode nem ser lido.</summary>
    public static void Move(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination))!);
        foreach (var suffix in CompanionSuffixes.Where(suffix => File.Exists(source + suffix)))
        {
            File.Move(source + suffix, destination + suffix, overwrite: true);
        }
    }

    public static void Delete(string file)
    {
        foreach (var suffix in CompanionSuffixes)
        {
            File.Delete(file + suffix);
        }
    }

    private static async Task<SqliteConnection> OpenAsync(string file, SqliteOpenMode mode, CancellationToken cancellationToken)
    {
        // Sem pool: o arquivo precisa ficar livre para ser movido ou substituído logo em seguida.
        var connection = new SqliteConnection(DatabaseOptions.GetConnectionString(file, mode, pooling: false));
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static async Task<string?> ReadTextAsync(SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return await command.ExecuteScalarAsync(cancellationToken) as string;
    }
}
