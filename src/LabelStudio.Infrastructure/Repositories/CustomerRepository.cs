using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="ICustomerRepository"/>
public sealed class CustomerRepository(IDbContextFactory<LabelStudioDbContext> contexts) : ICustomerRepository
{
    public async Task<PagedResult<Customer>> SearchAsync(string? text, PageRequest page, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        var query = context.Customers.AsNoTracking().Where(customer => !customer.IsAnonymized).MatchingText(text);
        var items = await query
            .OrderBy(customer => EF.Property<string>(customer, LabelStudioDbContext.SearchTextColumn))
            .ThenBy(customer => customer.Id)
            .Skip(page.Skip)
            .Take(page.Size)
            .ToListAsync(cancellationToken);
        return new PagedResult<Customer>(items, await query.CountAsync(cancellationToken));
    }

    public async Task<Customer?> FindAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.Customers.AsNoTracking().FirstOrDefaultAsync(customer => customer.Id == id, cancellationToken);
    }

    public async Task<Customer?> FindByDocumentAsync(string document, CancellationToken cancellationToken = default)
    {
        var text = TaxDocument.Clean(document);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return text.Length == 0
            ? null
            : await context.Customers.AsNoTracking().FirstOrDefaultAsync(customer => customer.Document == text, cancellationToken);
    }

    public async Task<IReadOnlyList<ValidationIssue>> SaveAsync(Customer customer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(customer);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var issues = await WriteAsync(context, customer, cancellationToken);
        if (issues.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return issues;
    }

    public async Task<bool> RemoveAsync(int id, DateTime now, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var hasSales = await context.Sales.AnyAsync(sale => sale.CustomerId == id, cancellationToken);
        if (!hasSales)
        {
            await context.Customers.Where(customer => customer.Id == id).ExecuteDeleteAsync(cancellationToken);
        }
        else if (await context.Customers.FirstOrDefaultAsync(customer => customer.Id == id, cancellationToken) is { } customer)
        {
            customer.Anonymize();
            customer.UpdatedAtUtc = now;
            SetSearchText(context, customer);
            await context.SaveChangesAsync(cancellationToken);
            var name = SearchText.Normalize(Customer.AnonymousName);
            await context.Database.ExecuteSqlAsync(
                $"""
                UPDATE "Sales" SET "CustomerName" = {Customer.AnonymousName}, "SearchText" = printf('%06d', "Number") || char(10) || {name}
                WHERE "CustomerId" = {id}
                """,
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return !hasSales;
    }

    public async Task<int> CountAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.Customers.CountAsync(customer => !customer.IsAnonymized, cancellationToken);
    }

    /// <summary>Grava um cliente dentro de uma transação já aberta.</summary>
    internal static async Task<IReadOnlyList<ValidationIssue>> WriteAsync(
        LabelStudioDbContext context, Customer customer, CancellationToken cancellationToken)
    {
        if (customer.Id != 0
            && !await context.Customers.AnyAsync(stored => stored.Id == customer.Id && !stored.IsAnonymized, cancellationToken))
        {
            return [ValidationIssue.Error("customer.missing", "Este cliente não existe mais.")];
        }

        if (customer.Document.Length > 0
            && await context.Customers.AsNoTracking().FirstOrDefaultAsync(
                other => other.Id != customer.Id && other.Document == customer.Document, cancellationToken) is { } owner)
        {
            var document = customer.Kind == CustomerKind.Company ? "CNPJ" : "CPF";
            return [ValidationIssue.Error("customer.document.duplicate", $"Este {document} já está no cadastro de {owner.Name}.")];
        }

        context.Update(customer);
        SetSearchText(context, customer);
        await context.SaveChangesAsync(cancellationToken);
        context.ChangeTracker.Clear();
        return [];
    }

    /// <summary>Documento e telefones entram com e sem pontuação, para serem encontrados dos dois jeitos.</summary>
    private static void SetSearchText(LabelStudioDbContext context, Customer customer) => context.SetSearchText(
        customer,
        customer.Name,
        customer.Document,
        TaxDocument.Format(customer.Document),
        customer.Phone,
        BrazilianFormat.Phone(customer.Phone),
        customer.WhatsApp,
        BrazilianFormat.Phone(customer.WhatsApp),
        customer.Email);
}
