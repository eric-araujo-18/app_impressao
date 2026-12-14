using System.Security.Cryptography;
using System.Text;

namespace LabelStudio.Desktop.Services;

/// <summary>
/// Garante uma única janela por pasta de dados. Abrir o programa de novo apenas traz a janela existente para a frente, o que
/// também evita dois processos alterando a mesma etiqueta em edição.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _activation;
    private RegisteredWaitHandle? _registration;

    private SingleInstance(Mutex mutex, EventWaitHandle activation)
    {
        _mutex = mutex;
        _activation = activation;
    }

    /// <summary>Assume a instância, ou avisa a que já está aberta e devolve nulo.</summary>
    public static SingleInstance? TryAcquire(string dataDirectory)
    {
        var identity = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDirectory)).ToUpperInvariant();
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))[..24];
        var activation = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\LabelStudio-{key}-ativar");
        var mutex = new Mutex(initiallyOwned: false, $@"Local\LabelStudio-{key}");
        if (TryOwn(mutex))
        {
            return new SingleInstance(mutex, activation);
        }

        activation.Set();
        activation.Dispose();
        mutex.Dispose();
        return null;
    }

    /// <summary>Executa a ação quando o usuário tentar abrir o programa outra vez.</summary>
    public void OnActivationRequested(Action activate) =>
        _registration = ThreadPool.RegisterWaitForSingleObject(
            _activation, (_, _) => activate(), state: null, Timeout.Infinite, executeOnlyOnce: false);

    public void Dispose()
    {
        _registration?.Unregister(null);
        _activation.Dispose();
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }

    private static bool TryOwn(Mutex mutex)
    {
        try
        {
            return mutex.WaitOne(TimeSpan.Zero);
        }
        catch (AbandonedMutexException)
        {
            // A instância anterior foi encerrada à força; o mutex passou a ser nosso.
            return true;
        }
    }
}
