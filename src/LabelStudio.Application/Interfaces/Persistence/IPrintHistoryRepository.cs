using LabelStudio.Domain.Entities;

namespace LabelStudio.Application.Interfaces.Persistence;

/// <summary>Acesso ao histórico de impressão.</summary>
public interface IPrintHistoryRepository
{
    /// <summary>Registros mais recentes primeiro.</summary>
    Task<IReadOnlyList<PrintHistoryEntry>> SearchAsync(string? text, int limit, CancellationToken cancellationToken = default);

    Task AddAsync(PrintHistoryEntry entry, CancellationToken cancellationToken = default);

    Task DeleteAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}
