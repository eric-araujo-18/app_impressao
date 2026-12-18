using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Persistence;

/// <summary>Configuração única de acesso ao arquivo SQLite.</summary>
internal static class DatabaseOptions
{
    /// <summary>Segundos de espera quando o outro aplicativo está gravando. As gravações duram milésimos; mais que isso é defeito.</summary>
    private const int BusyTimeoutSeconds = 15;

    public static string GetConnectionString(string databaseFile, SqliteOpenMode mode = SqliteOpenMode.ReadWriteCreate, bool pooling = true) =>
        new SqliteConnectionStringBuilder
        {
            DataSource = databaseFile,
            ForeignKeys = true,
            Mode = mode,
            Pooling = pooling,
            DefaultTimeout = BusyTimeoutSeconds,
        }.ToString();

    public static void Configure(DbContextOptionsBuilder builder, string databaseFile) =>
        builder.UseSqlite(GetConnectionString(databaseFile));
}
