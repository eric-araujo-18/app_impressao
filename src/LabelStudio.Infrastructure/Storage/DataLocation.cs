using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;

namespace LabelStudio.Infrastructure.Storage;

/// <summary>
/// Pasta de dados por usuário do Windows. Fica fora da pasta do programa, portanto atualizar ou reinstalar o aplicativo
/// não altera os dados.
/// </summary>
public sealed class DataLocation : IDataLocation
{
    /// <summary>Permite usar outra pasta sem alterar a configuração do usuário, por exemplo em testes ou em um pen drive.</summary>
    public const string EnvironmentVariable = "LABELSTUDIO_DATA";

    private const string DatabaseName = "labelstudio.db";
    private const string PointerName = "pasta-de-dados.txt";

    private readonly string _pointerFile;

    /// <param name="defaultDirectory">Pasta padrão; nulo usa a variável de ambiente ou a pasta do usuário no Windows.</param>
    public DataLocation(string? defaultDirectory = null)
    {
        DefaultDirectory = Path.GetFullPath(defaultDirectory ?? FindDefaultDirectory());
        _pointerFile = Path.Combine(DefaultDirectory, PointerName);
        var chosen = ReadPointer();
        DataDirectory = chosen ?? DefaultDirectory;
        IsMissing = chosen is not null && !Directory.Exists(chosen);
    }

    public string DataDirectory { get; }

    public string DefaultDirectory { get; }

    public string DatabaseFile => Path.Combine(DataDirectory, DatabaseName);

    /// <summary>Com a pasta escolhida inacessível, os registros vão para a pasta padrão, para que a falha fique documentada.</summary>
    public string LogsDirectory => Path.Combine(IsMissing ? DefaultDirectory : DataDirectory, "logs");

    public string SimulationDirectory => Path.Combine(DataDirectory, "Simulações");

    public string BackupsDirectory => Path.Combine(DataDirectory, "Cópias de segurança");

    public bool IsMissing { get; }

    public bool ContainsData(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);
        return File.Exists(Path.Combine(directory, DatabaseName));
    }

    public async Task MoveToAsync(string newDirectory, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newDirectory);
        var target = Path.GetFullPath(newDirectory);
        if (IsSameDirectory(target, DataDirectory))
        {
            throw new DataStoreException("Esta já é a pasta em uso.");
        }

        if (IsNetworkPath(target))
        {
            throw new DataStoreException("Escolha uma pasta deste computador. Em pastas de rede o banco de dados pode ser danificado.");
        }

        if (SingleInstance.IsOpen(SingleInstance.LabelStudio, DataDirectory) && SingleInstance.IsOpen(SingleInstance.StockManager, DataDirectory))
        {
            throw new DataStoreException("O LabelStudio e o StockManager usam a mesma pasta. Feche o outro programa antes de mudá-la.");
        }

        try
        {
            Directory.CreateDirectory(target);
            if (!ContainsData(target))
            {
                await Persistence.DatabaseFile.CopyAsync(DatabaseFile, Path.Combine(target, DatabaseName), cancellationToken);
                CopyIfExists(FileDraftStore.FileName, target);
            }

            if (IsSameDirectory(target, DefaultDirectory))
            {
                ResetToDefault();
            }
            else
            {
                Directory.CreateDirectory(DefaultDirectory);
                await File.WriteAllTextAsync(_pointerFile, target, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is SqliteException or IOException or UnauthorizedAccessException)
        {
            throw new DataStoreException("Não foi possível copiar os dados para essa pasta. Confira se há espaço e permissão de gravação.", exception);
        }
    }

    public void ResetToDefault()
    {
        if (File.Exists(_pointerFile))
        {
            File.Delete(_pointerFile);
        }
    }

    private static string FindDefaultDirectory()
    {
        var chosen = Environment.GetEnvironmentVariable(EnvironmentVariable);
        return string.IsNullOrWhiteSpace(chosen)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LabelStudio")
            : chosen;
    }

    private static bool IsSameDirectory(string first, string second) =>
        string.Equals(Path.TrimEndingDirectorySeparator(first), Path.TrimEndingDirectorySeparator(second), StringComparison.OrdinalIgnoreCase);

    private static bool IsNetworkPath(string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return true;
        }

        var root = Path.GetPathRoot(path);
        return !string.IsNullOrEmpty(root) && new DriveInfo(root).DriveType == DriveType.Network;
    }

    private string? ReadPointer()
    {
        if (!File.Exists(_pointerFile))
        {
            return null;
        }

        var path = File.ReadAllText(_pointerFile).Trim();
        return Path.IsPathFullyQualified(path) ? Path.GetFullPath(path) : null;
    }

    private void CopyIfExists(string fileName, string target)
    {
        var source = Path.Combine(DataDirectory, fileName);
        if (File.Exists(source))
        {
            File.Copy(source, Path.Combine(target, fileName), overwrite: true);
        }
    }
}
