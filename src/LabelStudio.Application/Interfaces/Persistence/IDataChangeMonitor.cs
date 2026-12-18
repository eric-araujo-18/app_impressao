namespace LabelStudio.Application.Interfaces.Persistence;

/// <summary>Percebe que o banco foi alterado, inclusive por outro aplicativo.</summary>
public interface IDataChangeMonitor
{
    /// <summary>Verdadeiro quando houve alguma gravação desde a última consulta.</summary>
    Task<bool> HasChangedAsync(CancellationToken cancellationToken = default);
}
