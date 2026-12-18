using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="IPictureRepository"/>
public sealed class PictureRepository(IDbContextFactory<LabelStudioDbContext> contexts) : IPictureRepository
{
    public async Task<byte[]?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.Pictures
            .Where(picture => picture.Id == id)
            .Select(picture => picture.Content)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<int> AddAsync(byte[] content, DateTime createdAtUtc, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var picture = new Picture { Content = content, CreatedAtUtc = createdAtUtc };
        context.Pictures.Add(picture);
        await context.SaveChangesAsync(cancellationToken);
        return picture.Id;
    }

    public async Task RemoveAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);

        // A foto de um produto nunca é apagada por aqui, mesmo que o identificador chegue errado.
        await context.Pictures
            .Where(picture => picture.Id == id && !context.ProductFamilies.Any(family => family.PictureId == id))
            .ExecuteDeleteAsync(cancellationToken);
    }
}
