using Microsoft.Data.Sqlite;

namespace LabelStudio.Infrastructure.Persistence;

/// <summary>Reconhece falhas do SQLite que têm uma explicação própria para o usuário.</summary>
public static class DatabaseErrors
{
    private const int BusyError = 5;
    private const int LockedError = 6;
    private const int UniqueConstraintError = 2067;

    /// <summary>Outro programa ficou gravando por mais tempo que a espera configurada.</summary>
    public static bool IsBusy(Exception exception) => Find(exception) is { SqliteErrorCode: BusyError or LockedError };

    /// <summary>O registro repetiria um valor que precisa ser exclusivo.</summary>
    internal static bool IsDuplicate(Exception exception) => Find(exception) is { SqliteExtendedErrorCode: UniqueConstraintError };

    private static SqliteException? Find(Exception? exception)
    {
        while (exception is not null and not SqliteException)
        {
            exception = exception.InnerException;
        }

        return exception as SqliteException;
    }
}
