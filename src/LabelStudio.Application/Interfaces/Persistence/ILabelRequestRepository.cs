using LabelStudio.Domain.Entities;

namespace LabelStudio.Application.Interfaces.Persistence;

/// <summary>Item de um pedido de etiquetas, com o produto como está agora no cadastro.</summary>
/// <param name="Product">Variação, com o produto.</param>
/// <param name="Quantity">Etiquetas a imprimir.</param>
/// <param name="UsesPromotionalPrice">Usa o preço promocional no lugar do de venda.</param>
/// <param name="HidesPrice">Sai sem o preço de varejo.</param>
/// <param name="HidesWholesalePrice">Sai sem o preço de atacado.</param>
public sealed record RequestedLabel(Product Product, int Quantity, bool UsesPromotionalPrice, bool HidesPrice = false, bool HidesWholesalePrice = false);

/// <summary>Pedidos de etiquetas, deixados no banco por um aplicativo e retirados pelo outro.</summary>
public interface ILabelRequestRepository
{
    /// <summary>Guarda um pedido no lugar de qualquer outro que ainda não tenha sido atendido.</summary>
    Task ReplaceAsync(LabelRequest request, CancellationToken cancellationToken = default);

    /// <summary>Retira o pedido à espera, para que seja atendido uma vez só.</summary>
    /// <param name="oldestUtc">Pedidos anteriores perderam a validade e são apenas apagados.</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    /// <returns>Itens na ordem do pedido, sem os produtos que não existem mais; vazio quando não há pedido.</returns>
    Task<IReadOnlyList<RequestedLabel>> TakeAsync(DateTime oldestUtc, CancellationToken cancellationToken = default);
}
