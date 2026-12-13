using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>Modelos de etiqueta reutilizáveis.</summary>
public interface ITemplateService
{
    /// <summary>Disparado quando modelos são incluídos, alterados ou excluídos.</summary>
    event EventHandler? Changed;

    Task<IReadOnlyList<LabelTemplate>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<LabelTemplate?> FindAsync(int id, CancellationToken cancellationToken = default);

    Task<OperationResult<LabelTemplate>> SaveAsync(LabelTemplate template, CancellationToken cancellationToken = default);

    Task<OperationResult<LabelTemplate>> DuplicateAsync(int id, CancellationToken cancellationToken = default);

    Task<OperationResult<LabelTemplate>> RenameAsync(int id, string newName, CancellationToken cancellationToken = default);

    Task DeleteAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Devolve o próprio nome quando livre, ou uma variação numerada ainda não usada.</summary>
    Task<string> GetAvailableNameAsync(string name, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="ITemplateService"/>
public sealed class TemplateService(ILabelTemplateRepository repository, TimeProvider clock) : ITemplateService
{
    public event EventHandler? Changed;

    public Task<IReadOnlyList<LabelTemplate>> GetAllAsync(CancellationToken cancellationToken = default) =>
        repository.GetAllAsync(cancellationToken);

    public Task<LabelTemplate?> FindAsync(int id, CancellationToken cancellationToken = default) =>
        repository.FindAsync(id, cancellationToken);

    public async Task<OperationResult<LabelTemplate>> SaveAsync(LabelTemplate template, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        template.Name = template.Name.Trim();
        template.Description = template.Description.Trim();
        var issues = LabelTemplateValidator.Validate(template);
        if (issues.HasErrors())
        {
            return Operation.Failure<LabelTemplate>(issues);
        }

        if (await repository.NameExistsAsync(template.Name, template.Id, cancellationToken))
        {
            return Operation.Failure<LabelTemplate>("template.name.duplicate", "Já existe um modelo com esse nome. Escolha outro.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        if (template.Id == 0)
        {
            template.CreatedAtUtc = now;
        }

        template.UpdatedAtUtc = now;
        await repository.SaveAsync(template, cancellationToken);
        Changed?.Invoke(this, EventArgs.Empty);
        return Operation.Success(template);
    }

    public async Task<OperationResult<LabelTemplate>> DuplicateAsync(int id, CancellationToken cancellationToken = default)
    {
        var original = await repository.FindAsync(id, cancellationToken);
        if (original is null)
        {
            return MissingTemplate();
        }

        var name = CopyName.Create(original.Name, LabelTemplate.NameMaxLength);
        return await SaveAsync(original.Duplicate(await GetAvailableNameAsync(name, cancellationToken)), cancellationToken);
    }

    public async Task<OperationResult<LabelTemplate>> RenameAsync(int id, string newName, CancellationToken cancellationToken = default)
    {
        var issues = LabelTemplateValidator.ValidateName(newName);
        if (issues.HasErrors())
        {
            return Operation.Failure<LabelTemplate>(issues);
        }

        var template = await repository.FindAsync(id, cancellationToken);
        if (template is null)
        {
            return MissingTemplate();
        }

        template.Name = newName;
        return await SaveAsync(template, cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        await repository.DeleteAsync(id, cancellationToken);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task<string> GetAvailableNameAsync(string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        var candidate = name.Trim();
        for (var number = 2; await repository.NameExistsAsync(candidate, exceptId: 0, cancellationToken); number++)
        {
            candidate = CopyName.WithNumber(name.Trim(), number, LabelTemplate.NameMaxLength);
        }

        return candidate;
    }

    private static OperationResult<LabelTemplate> MissingTemplate() =>
        Operation.Failure<LabelTemplate>("template.missing", "Este modelo não existe mais.");
}
