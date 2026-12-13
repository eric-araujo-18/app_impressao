using LabelStudio.Domain.Entities;

namespace LabelStudio.Application.Interfaces.Persistence;

/// <summary>Acesso às impressoras configuradas.</summary>
public interface IPrinterConfigurationRepository
{
    Task<IReadOnlyList<PrinterConfiguration>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<PrinterConfiguration?> FindAsync(int id, CancellationToken cancellationToken = default);

    Task SaveAsync(PrinterConfiguration printer, CancellationToken cancellationToken = default);

    Task DeleteAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Marca uma impressora como padrão e desmarca as demais na mesma transação.</summary>
    Task SetDefaultAsync(int id, CancellationToken cancellationToken = default);
}
