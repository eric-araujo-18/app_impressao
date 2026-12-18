using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>
/// Pedidos de etiquetas do StockManager para o LabelStudio. Vão só os identificadores e as quantidades: quem imprime lê o cadastro e usa
/// os próprios modelos e impressoras.
/// </summary>
public interface ILabelRequestService
{
    /// <summary>Guarda o pedido e chama o LabelStudio, abrindo-o se for preciso.</summary>
    Task<OperationResult> SendAsync(IReadOnlyList<LabelRequestItem> items, CancellationToken cancellationToken = default);

    /// <summary>Retira o pedido à espera, já com o conteúdo de cada etiqueta; vazio quando não há pedido.</summary>
    Task<IReadOnlyList<LabelContent>> TakeAsync(CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="ILabelRequestService"/>
public sealed class LabelRequestService(ILabelRequestRepository repository, ICompanionApp companion, TimeProvider clock) : ILabelRequestService
{
    /// <summary>Um pedido esquecido não deve aparecer quando o LabelStudio for aberto para outra coisa.</summary>
    public static TimeSpan Validity { get; } = TimeSpan.FromMinutes(15);

    public async Task<OperationResult> SendAsync(IReadOnlyList<LabelRequestItem> items, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        var chosen = items.Where(item => item.Quantity > 0).ToList();
        if (chosen.Count == 0)
        {
            return OperationResult.Failure("labels.empty", "Informe quantas etiquetas imprimir de pelo menos um produto.");
        }

        if (chosen.Sum(item => (long)item.Quantity) > LabelDocumentValidator.MaxContents)
        {
            return OperationResult.Failure("labels.limit", $"O limite é de {LabelDocumentValidator.MaxContents:N0} etiquetas por pedido.");
        }

        if (!companion.IsInstalled)
        {
            return OperationResult.Failure(
                "labels.companion", $"O {companion.Name} não foi encontrado neste computador. Instale a versão que traz os dois aplicativos.");
        }

        await repository.ReplaceAsync(new LabelRequest { CreatedAtUtc = clock.GetUtcNow().UtcDateTime, Items = chosen }, cancellationToken);
        companion.Open();
        return OperationResult.Success;
    }

    public async Task<IReadOnlyList<LabelContent>> TakeAsync(CancellationToken cancellationToken = default)
    {
        var requested = await repository.TakeAsync(clock.GetUtcNow().UtcDateTime - Validity, cancellationToken);
        return [.. requested.SelectMany(label => Enumerable.Repeat(CreateContent(label), label.Quantity)).Take(LabelDocumentValidator.MaxContents)];
    }

    private static LabelContent CreateContent(RequestedLabel label)
    {
        var content = LabelContent.FromProduct(label.Product);
        if (label is { UsesPromotionalPrice: true, Product.PromotionalPrice: { } promotional })
        {
            content = content with { Price = promotional };
        }

        return content with
        {
            Price = label.HidesPrice ? null : content.Price,
            WholesalePrice = label.HidesWholesalePrice ? null : content.WholesalePrice,
        };
    }
}
