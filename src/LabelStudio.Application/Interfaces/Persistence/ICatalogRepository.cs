using LabelStudio.Application.DTOs;
using LabelStudio.Domain.Entities;

namespace LabelStudio.Application.Interfaces.Persistence;

/// <summary>Cadastro de produtos e variações, o mesmo para os dois aplicativos.</summary>
public interface ICatalogRepository
{
    /// <summary>Produtos em ordem alfabética, com as variações e a categoria.</summary>
    Task<PagedResult<ProductFamily>> SearchAsync(CatalogFilter filter, PageRequest page, CancellationToken cancellationToken = default);

    /// <summary>Variações em ordem alfabética, com o produto e a categoria.</summary>
    Task<PagedResult<Product>> SearchVariationsAsync(CatalogFilter filter, PageRequest page, CancellationToken cancellationToken = default);

    /// <summary>Variações na ordem pedida; as que não existem mais são ignoradas.</summary>
    Task<IReadOnlyList<Product>> GetVariationsAsync(IReadOnlyCollection<int> productIds, CancellationToken cancellationToken = default);

    Task<ProductFamily?> FindAsync(int familyId, CancellationToken cancellationToken = default);

    /// <summary>Produto a que uma variação pertence.</summary>
    Task<ProductFamily?> FindByVariationAsync(int productId, CancellationToken cancellationToken = default);

    /// <summary>Variação com exatamente este código de barras ou, na falta dele, este código.</summary>
    Task<Product?> FindByCodeAsync(string code, CancellationToken cancellationToken = default);

    /// <summary>Inclui ou atualiza em uma única transação. Nada é gravado quando há problemas.</summary>
    Task<CatalogSaveResult> SaveAsync(CatalogSave save, CancellationToken cancellationToken = default);

    Task SetActiveAsync(IReadOnlyCollection<int> familyIds, bool isActive, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>Apaga os produtos sem histórico, com todas as variações, e desativa os demais.</summary>
    Task<CatalogRemoval> RemoveAsync(IReadOnlyCollection<int> familyIds, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>Apaga as variações sem histórico e desativa as demais. Um produto que fica sem variações é apagado.</summary>
    Task<CatalogRemoval> RemoveVariationsAsync(IReadOnlyCollection<int> productIds, DateTime now, CancellationToken cancellationToken = default);

    /// <summary>Troca códigos repetidos e preenche os vazios com a numeração da loja.</summary>
    /// <returns>Quantas variações mudaram.</returns>
    Task<int> GenerateMissingCodesAsync(DateTime now, CancellationToken cancellationToken = default);

    Task<int> CountMissingCodesAsync(CancellationToken cancellationToken = default);

    /// <summary>Variações ativas de produtos ativos.</summary>
    Task<int> CountAvailableAsync(CancellationToken cancellationToken = default);

    Task<CatalogSuggestions> GetSuggestionsAsync(CancellationToken cancellationToken = default);

    Task<byte[]?> GetPictureAsync(int pictureId, CancellationToken cancellationToken = default);
}
