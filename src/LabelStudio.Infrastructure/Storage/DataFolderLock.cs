using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Storage;

namespace LabelStudio.Infrastructure.Storage;

/// <summary>
/// Coordena os aplicativos que usam a mesma pasta de dados. Cada um mantém um arquivo aberto em modo compartilhado enquanto está em
/// execução; quem precisa trocar ou atualizar o banco tenta abri-lo só para si, o que só dá certo quando não há outro. O Windows
/// fecha os arquivos mesmo quando um programa é encerrado à força, portanto a trava nunca fica para trás.
/// </summary>
public sealed class DataFolderLock(IDataLocation location) : IDisposable
{
    internal const string OpeningName = "abertura.lock";
    internal const string UsageName = "em-uso.lock";

    private static readonly TimeSpan OpeningTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(100);

    private FileStream? _usage;

    /// <summary>Espera a vez de preparar o banco: só um processo por vez confere, restaura e atualiza.</summary>
    public async Task<IDisposable> EnterOpeningAsync(CancellationToken cancellationToken = default)
    {
        var deadline = DateTime.UtcNow + OpeningTimeout;
        while (true)
        {
            if (TryOpen(OpeningName, FileShare.None) is { } turn)
            {
                return turn;
            }

            if (DateTime.UtcNow > deadline)
            {
                throw new DataStoreException("Outro programa está preparando os dados e ainda não terminou. Aguarde um pouco e tente novamente.");
            }

            await Task.Delay(RetryInterval, cancellationToken);
        }
    }

    /// <summary>Usa a pasta sem mais ninguém, até o resultado ser liberado.</summary>
    /// <returns>Nulo quando outro aplicativo está com os dados abertos.</returns>
    public IDisposable? TryUseAlone()
    {
        _usage?.Dispose();
        _usage = null;
        return TryOpen(UsageName, FileShare.None);
    }

    /// <summary>Registra que este aplicativo está usando os dados, até ser encerrado.</summary>
    public void Use() => _usage ??= TryOpen(UsageName, FileShare.Read)
        ?? throw new DataStoreException("Outro programa está trocando o banco de dados. Aguarde um pouco e tente novamente.");

    public void Dispose()
    {
        _usage?.Dispose();
        _usage = null;
    }

    private FileStream? TryOpen(string name, FileShare share)
    {
        var access = share == FileShare.None ? FileAccess.ReadWrite : FileAccess.Read;
        try
        {
            return new FileStream(Path.Combine(location.DataDirectory, name), FileMode.OpenOrCreate, access, share);
        }
        catch (IOException exception) when (exception is not (DirectoryNotFoundException or FileNotFoundException or DriveNotFoundException))
        {
            return null;
        }
    }
}
