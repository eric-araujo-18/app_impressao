using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="IProductRepository"/>
public sealed class ProductRepository(IDbContextFactory<LabelStudioDbContext> contexts) : IProductRepository
{
    public async Task<IReadOnlyList<Product>> SearchAsync(string? text, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.Products
            .AsNoTracking()
            .MatchingText(text)
            .OrderBy(product => EF.Property<string>(product, LabelStudioDbContext.SearchTextColumn))
            .ThenBy(product => product.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Product>> GetByIdsAsync(
        IReadOnlyCollection<int> ids,
        CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var products = await context.Products
            .AsNoTracking()
            .Where(product => ids.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);

        // A ordem pedida é mantida: ela define a posição de cada produto na composição.
        return [.. ids.Where(products.ContainsKey).Select(id => products[id])];
    }

    public async Task<Product?> FindAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.Products.AsNoTracking().FirstOrDefaultAsync(product => product.Id == id, cancellationToken);
    }

    public async Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.Products.CountAsync(cancellationToken);
    }

    public async Task SaveAsync(Product product, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(product);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        context.Update(product);
        context.SetSearchText(product, product.Name, product.Code, product.Barcode, product.Size, product.Color);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await context.Products.Where(product => ids.Contains(product.Id)).ExecuteDeleteAsync(cancellationToken);
    }
}
