namespace LabelStudio.Application.Interfaces.Persistence;

/// <summary>O que aconteceu ao abrir o banco de dados.</summary>
public enum DatabaseStartupState
{
    /// <summary>Banco existente, íntegro e atualizado.</summary>
    Ready = 0,

    /// <summary>Banco criado agora, com os modelos de exemplo.</summary>
    Created = 1,

    /// <summary>O banco estava danificado; foi preservado em outro arquivo e um novo foi criado.</summary>
    Recovered = 2,

    /// <summary>Havia uma restauração agendada, mas outro aplicativo está com os dados abertos; ela continua agendada.</summary>
    RestorePostponed = 3,
}

/// <param name="State">Situação do banco.</param>
/// <param name="PreservedFile">Cópia do banco danificado, quando houve recuperação.</param>
public sealed record DatabaseStartupResult(DatabaseStartupState State, string? PreservedFile = null);

/// <summary>Cria, atualiza e confere o banco de dados local.</summary>
public interface IDatabaseInitializer
{
    Task<DatabaseStartupResult> InitializeAsync(CancellationToken cancellationToken = default);
}

/// <summary>Cópias de segurança e mudança de local do banco de dados.</summary>
public interface IDatabaseMaintenance
{
    /// <summary>Extensão das cópias de segurança.</summary>
    const string BackupExtension = ".lsbackup";

    /// <summary>Grava uma cópia consistente do banco, mesmo com o aplicativo aberto.</summary>
    Task BackupAsync(string destinationFile, CancellationToken cancellationToken = default);

    /// <summary>Confere se um arquivo é um banco do LabelStudio íntegro.</summary>
    Task<bool> IsValidBackupAsync(string file, CancellationToken cancellationToken = default);

    /// <summary>Agenda a restauração; ela é aplicada na próxima abertura, antes de o banco ser usado.</summary>
    Task ScheduleRestoreAsync(string backupFile, CancellationToken cancellationToken = default);
}
