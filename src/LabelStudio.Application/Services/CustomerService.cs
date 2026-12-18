using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>Clientes da loja.</summary>
public interface ICustomerService
{
    /// <summary>Pesquisa por nome, CPF, CNPJ, telefone ou WhatsApp, com ou sem pontuação.</summary>
    Task<PagedResult<Customer>> SearchAsync(string? text, PageRequest page, CancellationToken cancellationToken = default);

    Task<Customer?> FindAsync(int id, CancellationToken cancellationToken = default);

    Task<OperationResult<Customer>> SaveAsync(Customer customer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Apaga o cliente. Quando há vendas no nome dele, elas permanecem e só os dados pessoais são apagados, o que não pode ser desfeito.
    /// </summary>
    /// <returns>Verdadeiro quando o registro deixou de existir; falso quando restaram as vendas, sem identificação.</returns>
    Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="ICustomerService"/>
public sealed class CustomerService(ICustomerRepository repository, StoreEvents events, AccessControl access, TimeProvider clock) : ICustomerService
{
    public Task<PagedResult<Customer>> SearchAsync(string? text, PageRequest page, CancellationToken cancellationToken = default) =>
        repository.SearchAsync(text, page, cancellationToken);

    public Task<Customer?> FindAsync(int id, CancellationToken cancellationToken = default) => repository.FindAsync(id, cancellationToken);

    public async Task<OperationResult<Customer>> SaveAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(customer);
        if (await access.DemandAsync(AccessRight.ManageCustomers, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<Customer>(denied.Issues);
        }

        var prepared = customer.Clone();
        prepared.Normalize();
        var now = clock.GetUtcNow().UtcDateTime;
        var issues = CustomerValidator.Validate(prepared, DateOnly.FromDateTime(clock.GetLocalNow().DateTime));
        if (!issues.HasErrors())
        {
            prepared.CreatedAtUtc = prepared.Id == 0 ? now : prepared.CreatedAtUtc;
            prepared.UpdatedAtUtc = now;
            issues = await repository.SaveAsync(prepared, cancellationToken);
        }

        if (issues.HasErrors())
        {
            return Operation.Failure<Customer>(issues);
        }

        events.NotifyChanged();
        return Operation.Success(prepared);
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        await access.EnsureAsync(AccessRight.RemoveCustomers, cancellationToken);
        var isGone = await repository.RemoveAsync(id, clock.GetUtcNow().UtcDateTime, cancellationToken);
        events.NotifyChanged();
        return isGone;
    }
}
