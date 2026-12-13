namespace LabelStudio.Application.Interfaces.Storage;

/// <summary>Pastas e arquivos de dados do usuário.</summary>
public interface IDataLocation
{
    /// <summary>Pasta de dados em uso.</summary>
    string DataDirectory { get; }

    /// <summary>Pasta usada quando o usuário não escolhe outra.</summary>
    string DefaultDirectory { get; }

    string DatabaseFile { get; }

    string LogsDirectory { get; }

    /// <summary>Onde as impressões simuladas são gravadas.</summary>
    string SimulationDirectory { get; }

    string BackupsDirectory { get; }

    /// <summary>Verdadeiro quando a pasta escolhida pelo usuário não está acessível, por exemplo em uma unidade removida.</summary>
    bool IsMissing { get; }

    /// <summary>Indica se a pasta já contém um banco do LabelStudio.</summary>
    bool ContainsData(string directory);

    /// <summary>
    /// Passa a usar outra pasta a partir da próxima abertura. Os dados atuais são copiados para ela, a menos que ela já
    /// contenha dados do LabelStudio, que são mantidos. Os arquivos da pasta antiga não são apagados.
    /// </summary>
    /// <exception cref="Persistence.DataStoreException">A pasta não pode ser usada.</exception>
    Task MoveToAsync(string newDirectory, CancellationToken cancellationToken = default);

    /// <summary>Volta a usar a pasta padrão a partir da próxima abertura.</summary>
    void ResetToDefault();
}
