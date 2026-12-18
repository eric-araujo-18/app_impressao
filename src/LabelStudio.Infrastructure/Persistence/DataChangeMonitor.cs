using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Storage;
using Microsoft.Data.Sqlite;

namespace LabelStudio.Infrastructure.Persistence;

/// <inheritdoc cref="IDataChangeMonitor"/>
/// <remarks>O SQLite muda o número de versão visto por uma conexão sempre que outra grava; por isso esta fica aberta.</remarks>
public sealed class DataChangeMonitor(IDataLocation location) : IDataChangeMonitor, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private SqliteConnection? _connection;
    private long _version;

    public async Task<bool> HasChangedAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_connection is null)
            {
                _connection = new SqliteConnection(
                    DatabaseOptions.GetConnectionString(location.DatabaseFile, SqliteOpenMode.ReadWrite, pooling: false));
                await _connection.OpenAsync(cancellationToken);
            }

            await using var command = _connection.CreateCommand();
            command.CommandText = "PRAGMA data_version";
            var version = (long)(await command.ExecuteScalarAsync(cancellationToken) ?? 0L);
            var hasChanged = version != _version;
            _version = version;
            return hasChanged;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _connection?.Dispose();
        _gate.Dispose();
    }
}
