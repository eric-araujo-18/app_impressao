using System.Globalization;
using System.Text;
using LabelStudio.Application.Interfaces.Storage;
using Microsoft.Extensions.Logging;

namespace LabelStudio.Infrastructure.Logging;

/// <summary>Registra eventos em arquivos de texto diários, na pasta de dados. Nada é enviado para fora do computador.</summary>
public sealed class FileLoggerProvider(IDataLocation location, AppIdentity identity, TimeProvider clock) : ILoggerProvider
{
    private const int RetainedFiles = 30;
    private const long MaxFileSize = 5 * 1024 * 1024;

    private readonly Lock _gate = new();

    /// <summary>Cada aplicativo escreve nos próprios arquivos, pois os dois podem estar abertos ao mesmo tempo.</summary>
    private readonly string _filePrefix = identity.Name.ToLowerInvariant() + "-";

    private StreamWriter? _writer;
    private DateOnly _day;
    private bool _isDisabled;

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName[(categoryName.LastIndexOf('.') + 1)..]);

    public void Dispose()
    {
        lock (_gate)
        {
            _writer?.Dispose();
            _writer = null;
            _isDisabled = true;
        }
    }

    internal void Write(LogLevel level, string category, string message, Exception? exception)
    {
        lock (_gate)
        {
            if (_isDisabled)
            {
                return;
            }

            try
            {
                var now = clock.GetLocalNow();
                var writer = GetWriter(DateOnly.FromDateTime(now.DateTime));
                writer.WriteLine(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{now:yyyy-MM-dd HH:mm:ss.fff} [{GetLevelName(level)}] {category}: {message}"));
                if (exception is not null)
                {
                    writer.WriteLine(exception);
                }
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                // Sem espaço ou permissão, o aplicativo continua funcionando sem registro.
                _isDisabled = true;
            }
        }
    }

    private static string GetLevelName(LogLevel level) => level switch
    {
        LogLevel.Critical => "CRÍTICO",
        LogLevel.Error => "ERRO",
        LogLevel.Warning => "AVISO",
        LogLevel.Information => "INFO",
        _ => "DETALHE",
    };

    private StreamWriter GetWriter(DateOnly day)
    {
        if (_writer is not null && _day == day && _writer.BaseStream.Length < MaxFileSize)
        {
            return _writer;
        }

        _writer?.Dispose();
        _writer = null;
        Directory.CreateDirectory(location.LogsDirectory);
        var stream = new FileStream(FindFile(day), FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        _writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)) { AutoFlush = true };
        _day = day;
        DeleteOldFiles();
        return _writer;
    }

    private string FindFile(DateOnly day)
    {
        var name = _filePrefix + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var file = new FileInfo(Path.Combine(location.LogsDirectory, $"{name}.log"));
        for (var number = 2; file is { Exists: true, Length: >= MaxFileSize }; number++)
        {
            file = new FileInfo(Path.Combine(location.LogsDirectory, $"{name}-{number}.log"));
        }

        return file.FullName;
    }

    private void DeleteOldFiles()
    {
        var oldFiles = new DirectoryInfo(location.LogsDirectory)
            .GetFiles(_filePrefix + "*.log")
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .Skip(RetainedFiles);
        foreach (var file in oldFiles)
        {
            file.Delete();
        }
    }

    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                provider.Write(logLevel, category, formatter(state, exception), exception);
            }
        }
    }
}
