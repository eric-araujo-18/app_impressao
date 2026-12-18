using System.Diagnostics;
using System.Runtime.InteropServices;
using LabelStudio.Application.Interfaces.Storage;

namespace LabelStudio.Infrastructure.Storage;

/// <inheritdoc cref="ICompanionApp"/>
public sealed partial class CompanionApp(AppIdentity identity, IDataLocation location) : ICompanionApp
{
    private const uint AnyProcess = uint.MaxValue;

    public string Name { get; } = identity.Name == SingleInstance.LabelStudio ? SingleInstance.StockManager : SingleInstance.LabelStudio;

    public bool IsOpen => SingleInstance.IsOpen(Name, location.DataDirectory);

    public bool IsInstalled => IsOpen || FindExecutable() is not null;

    public bool Open()
    {
        // O Windows só deixa uma janela passar à frente quando o programa em uso permite.
        _ = AllowSetForegroundWindow(AnyProcess);
        if (SingleInstance.TryCall(Name, location.DataDirectory))
        {
            return true;
        }

        if (FindExecutable() is not { } executable)
        {
            return false;
        }

        using var process = Process.Start(new ProcessStartInfo(executable) { WorkingDirectory = Path.GetDirectoryName(executable) });
        return true;
    }

    /// <summary>Os dois são instalados na mesma pasta. Ao desenvolver, cada um fica na saída do próprio projeto.</summary>
    private string? FindExecutable()
    {
        var folder = AppContext.BaseDirectory;
        string[] candidates = [folder, folder.Replace($"{identity.Name}.Desktop", $"{Name}.Desktop", StringComparison.OrdinalIgnoreCase)];
        return candidates.Select(candidate => Path.Combine(candidate, $"{Name}.exe")).FirstOrDefault(File.Exists);
    }

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(uint processId);
}
