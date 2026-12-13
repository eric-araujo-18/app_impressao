using LabelStudio.Domain.Entities;

namespace LabelStudio.Application.Interfaces.Persistence;

/// <summary>Acesso ao cadastro de produtos.</summary>
public interface IProductRepository
{
    /// <summary>Pesquisa por nome, código, código de barras, tamanho ou cor; texto vazio lista todos, em ordem alfabética.</summary>
    Task<IReadOnlyList<Product>> SearchAsync(string? text, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Product>> GetByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    Task<Product?> FindAsync(int id, CancellationToken cancellationToken = default);

    Task<int> CountAsync(CancellationToken cancellationToken = default);

    /// <summary>Inclui ou atualiza, conforme o identificador.</summary>
    Task SaveAsync(Product product, CancellationToken cancellationToken = default);

    Task DeleteAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);
}
