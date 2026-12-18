using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>Categorias e subcategorias de produtos.</summary>
public interface ICategoryService
{
    Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CategorySummary>> GetSummariesAsync(CancellationToken cancellationToken = default);

    Task<OperationResult> SaveAsync(Category category, CancellationToken cancellationToken = default);

    /// <summary>Cria as categorias mais comuns em uma loja de roupas, sem mexer nas que já existem.</summary>
    Task AddSuggestedAsync(CancellationToken cancellationToken = default);

    /// <summary>Apaga uma categoria; os produtos dela passam para outra ou ficam sem categoria.</summary>
    Task<OperationResult> DeleteAsync(int id, int? moveProductsTo, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="ICategoryService"/>
public sealed class CategoryService(ICategoryRepository repository, StoreEvents events, AccessControl access, TimeProvider clock) : ICategoryService
{
    public static IReadOnlyList<string> Suggested { get; } = ["Camisas", "Calças", "Bermudas", "Calçados", "Acessórios", "Outros"];

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken = default) => repository.GetAllAsync(cancellationToken);

    public Task<IReadOnlyList<CategorySummary>> GetSummariesAsync(CancellationToken cancellationToken = default) =>
        repository.GetSummariesAsync(cancellationToken);

    public async Task<OperationResult> SaveAsync(Category category, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(category);
        if (await access.DemandAsync(AccessRight.EditProducts, cancellationToken) is { Succeeded: false } denied)
        {
            return denied;
        }

        category.Normalize();
        var issues = CategoryValidator.Validate(category);
        if (!issues.HasErrors())
        {
            category.CreatedAtUtc = category.Id == 0 ? Now : category.CreatedAtUtc;
            category.UpdatedAtUtc = Now;
            issues = await repository.SaveAsync(category, cancellationToken);
        }

        return Finish(issues);
    }

    public async Task AddSuggestedAsync(CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(AccessRight.EditProducts, cancellationToken);
        foreach (var name in Suggested)
        {
            // Um nome repetido é recusado e simplesmente não é incluído de novo.
            await repository.SaveAsync(new Category { Name = name, CreatedAtUtc = Now, UpdatedAtUtc = Now }, cancellationToken);
        }

        events.NotifyChanged();
    }

    public async Task<OperationResult> DeleteAsync(int id, int? moveProductsTo, CancellationToken cancellationToken = default) =>
        await access.DemandAsync(AccessRight.RemoveProducts, cancellationToken) is { Succeeded: false } denied
            ? denied
            : Finish(await repository.DeleteAsync(id, moveProductsTo, Now, cancellationToken));

    private OperationResult Finish(IReadOnlyList<ValidationIssue> issues)
    {
        if (issues.HasErrors())
        {
            return OperationResult.Failure(issues);
        }

        events.NotifyChanged();
        return OperationResult.Success;
    }
}
