using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="ILabelRequestRepository"/>
public sealed class LabelRequestRepository(IDbContextFactory<LabelStudioDbContext> contexts) : ILabelRequestRepository
{
    public async Task ReplaceAsync(LabelRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await context.LabelRequests.ExecuteDeleteAsync(cancellationToken);
        context.LabelRequests.Add(request);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RequestedLabel>> TakeAsync(DateTime oldestUtc, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        if (!await context.LabelRequests.AnyAsync(cancellationToken))
        {
            // Sem pedido, que é o caso mais comum, nem chega a abrir uma gravação.
            return [];
        }

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var request = await context.LabelRequests
            .AsNoTracking()
            .Include(candidate => candidate.Items.OrderBy(item => item.Id))
            .Where(candidate => candidate.CreatedAtUtc >= oldestUtc)
            .OrderByDescending(candidate => candidate.Id)
            .FirstOrDefaultAsync(cancellationToken);
        await context.LabelRequests.ExecuteDeleteAsync(cancellationToken);
        var ids = request?.Items.Select(item => item.ProductPublicId).ToList() ?? [];
        var products = await context.Products
            .AsNoTracking()
            .Include(product => product.Family)
            .Where(product => ids.Contains(product.PublicId))
            .ToDictionaryAsync(product => product.PublicId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return request is null
            ? []
            :
            [
                .. request.Items
                    .Where(item => products.ContainsKey(item.ProductPublicId))
                    .Select(item => new RequestedLabel(
                        products[item.ProductPublicId], item.Quantity, item.UsesPromotionalPrice, item.HidesPrice, item.HidesWholesalePrice)),
            ];
    }
}
