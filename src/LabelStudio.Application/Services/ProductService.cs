using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>Cadastro opcional de produtos.</summary>
public interface IProductService
{
    /// <summary>Disparado quando produtos são incluídos, alterados ou excluídos.</summary>
    event EventHandler? Changed;

    Task<IReadOnlyList<Product>> SearchAsync(string? text, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Product>> GetByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    Task<OperationResult<Product>> SaveAsync(Product product, CancellationToken cancellationToken = default);

    /// <summary>Cria uma cópia já gravada, com o nome identificado como cópia.</summary>
    Task<OperationResult<Product>> DuplicateAsync(int id, CancellationToken cancellationToken = default);

    Task DeleteAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IProductService"/>
public sealed class ProductService(IProductRepository repository, TimeProvider clock) : IProductService
{
    public event EventHandler? Changed;

    public Task<IReadOnlyList<Product>> SearchAsync(string? text, CancellationToken cancellationToken = default) =>
        repository.SearchAsync(text, cancellationToken);

    public Task<IReadOnlyList<Product>> GetByIdsAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default) =>
        repository.GetByIdsAsync(ids, cancellationToken);

    public async Task<OperationResult<Product>> SaveAsync(Product product, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(product);
        product.Normalize();
        var issues = ProductValidator.Validate(product);
        if (issues.HasErrors())
        {
            return Operation.Failure<Product>(issues);
        }

        var now = clock.GetUtcNow().UtcDateTime;
        if (product.Id == 0)
        {
            product.CreatedAtUtc = now;
        }

        product.UpdatedAtUtc = now;
        await repository.SaveAsync(product, cancellationToken);
        Changed?.Invoke(this, EventArgs.Empty);
        return Operation.Success(product);
    }

    public async Task<OperationResult<Product>> DuplicateAsync(int id, CancellationToken cancellationToken = default)
    {
        var original = await repository.FindAsync(id, cancellationToken);
        if (original is null)
        {
            return Operation.Failure<Product>("product.missing", "Este produto não existe mais.");
        }

        var copy = original.Clone();
        copy.Id = 0;
        copy.Name = CopyName.Create(original.Name, Product.NameMaxLength);
        return await SaveAsync(copy, cancellationToken);
    }

    public async Task DeleteAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        await repository.DeleteAsync(ids, cancellationToken);
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
