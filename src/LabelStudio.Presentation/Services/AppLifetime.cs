using System.Diagnostics;

namespace LabelStudio.Presentation.Services;

/// <summary>Encerramento e reinício do aplicativo e abertura de pastas no Explorador de Arquivos.</summary>
public sealed class AppLifetime
{
    /// <summary>Argumento com o processo que deve terminar antes de o novo continuar.</summary>
    public const string WaitArgument = "--aguardar";

    private static readonly TimeSpan PreviousInstanceTimeout = TimeSpan.FromSeconds(15);

    /// <summary>Verdadeiro quando o aplicativo deve ser aberto de novo depois de encerrar.</summary>
    public bool IsRestartRequested { get; private set; }

    /// <summary>Fecha e abre o aplicativo, para aplicar mudanças feitas antes da abertura do banco de dados.</summary>
    public void Restart()
    {
        IsRestartRequested = true;
        System.Windows.Application.Current.Shutdown();
    }

    public static void StartNewProcess()
    {
        if (Environment.ProcessPath is { } executable)
        {
            using var process = Process.Start(new ProcessStartInfo(executable, [WaitArgument, $"{Environment.ProcessId}"]));
        }
    }

    /// <summary>Em um reinício, espera o processo anterior liberar o banco de dados.</summary>
    public static void WaitForPreviousInstance(IReadOnlyList<string> arguments)
    {
        if (arguments.Count < 2 || arguments[0] != WaitArgument || !int.TryParse(arguments[1], out var processId))
        {
            return;
        }

        try
        {
            using var previous = Process.GetProcessById(processId);
            previous.WaitForExit(PreviousInstanceTimeout);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            // O processo já terminou.
        }
    }

    /// <summary>Abre uma pasta ou um arquivo com o programa padrão do Windows.</summary>
    public static void OpenPath(string path)
    {
        using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }
}
