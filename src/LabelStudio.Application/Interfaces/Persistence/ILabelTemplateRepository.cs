using LabelStudio.Domain.Entities;

namespace LabelStudio.Application.Interfaces.Persistence;

/// <summary>Acesso aos modelos de etiqueta e seus elementos.</summary>
public interface ILabelTemplateRepository
{
    Task<IReadOnlyList<LabelTemplate>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<LabelTemplate?> FindAsync(int id, CancellationToken cancellationToken = default);

    Task<int> CountAsync(CancellationToken cancellationToken = default);

    Task<bool> NameExistsAsync(string name, int exceptId, CancellationToken cancellationToken = default);

    /// <summary>Inclui ou atualiza o modelo e substitui todos os seus elementos.</summary>
    Task SaveAsync(LabelTemplate template, CancellationToken cancellationToken = default);

    Task DeleteAsync(int id, CancellationToken cancellationToken = default);
}
