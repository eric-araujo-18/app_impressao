using System.Security.Cryptography;
using System.Text;

namespace LabelStudio.Infrastructure.Storage;

/// <summary>
/// Garante uma única janela de cada aplicativo por pasta de dados. Abrir o programa de novo apenas traz a janela existente para a
/// frente, o que também evita dois processos alterando a mesma etiqueta em edição. Pelo mesmo caminho, um aplicativo percebe e
/// chama o outro.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    public const string LabelStudio = "LabelStudio";
    public const string StockManager = "StockManager";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _activation;
    private RegisteredWaitHandle? _registration;

    private SingleInstance(Mutex mutex, EventWaitHandle activation)
    {
        _mutex = mutex;
        _activation = activation;
    }

    /// <summary>Assume a instância, ou avisa a que já está aberta e devolve nulo.</summary>
    /// <param name="application">Nome do aplicativo.</param>
    /// <param name="dataDirectory">Pasta de dados em uso.</param>
    public static SingleInstance? TryAcquire(string application, string dataDirectory)
    {
        var activation = new EventWaitHandle(false, EventResetMode.AutoReset, GetEventName(application, dataDirectory));
        var mutex = new Mutex(initiallyOwned: false, GetMutexName(application, dataDirectory));
        if (TryOwn(mutex))
        {
            return new SingleInstance(mutex, activation);
        }

        activation.Set();
        activation.Dispose();
        mutex.Dispose();
        return null;
    }

    /// <summary>Indica se o aplicativo está aberto com essa pasta de dados.</summary>
    public static bool IsOpen(string application, string dataDirectory)
    {
        if (!Mutex.TryOpenExisting(GetMutexName(application, dataDirectory), out var mutex))
        {
            return false;
        }

        mutex.Dispose();
        return true;
    }

    /// <summary>Chama a atenção do aplicativo, como se o usuário o abrisse outra vez.</summary>
    /// <returns>Falso quando ele não está aberto.</returns>
    public static bool TryCall(string application, string dataDirectory)
    {
        if (!IsOpen(application, dataDirectory)
            || !EventWaitHandle.TryOpenExisting(GetEventName(application, dataDirectory), out var activation))
        {
            return false;
        }

        activation.Set();
        activation.Dispose();
        return true;
    }

    /// <summary>Executa a ação quando o usuário tentar abrir o programa outra vez ou o outro aplicativo o chamar.</summary>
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

    private static string GetMutexName(string application, string dataDirectory)
    {
        // O formato é o mesmo desde a versão 1.0.0: é assim que uma instalação antiga aberta é percebida.
        var identity = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDirectory)).ToUpperInvariant();
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))[..24];
        return $@"Local\{application}-{key}";
    }

    private static string GetEventName(string application, string dataDirectory) => GetMutexName(application, dataDirectory) + "-ativar";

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
