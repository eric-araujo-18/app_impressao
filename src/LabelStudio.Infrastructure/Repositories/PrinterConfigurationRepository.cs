using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Domain.Entities;
using LabelStudio.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Repositories;

/// <inheritdoc cref="IPrinterConfigurationRepository"/>
public sealed class PrinterConfigurationRepository(IDbContextFactory<LabelStudioDbContext> contexts)
    : IPrinterConfigurationRepository
{
    public async Task<IReadOnlyList<PrinterConfiguration>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.PrinterConfigurations
            .AsNoTracking()
            .OrderBy(printer => printer.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<PrinterConfiguration?> FindAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        return await context.PrinterConfigurations
            .AsNoTracking()
            .FirstOrDefaultAsync(printer => printer.Id == id, cancellationToken);
    }

    public async Task SaveAsync(PrinterConfiguration printer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(printer);
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        context.Update(printer);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await context.PrinterConfigurations.Where(printer => printer.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task SetDefaultAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var context = await contexts.CreateDbContextAsync(cancellationToken);
        await context.PrinterConfigurations.ExecuteUpdateAsync(
            setters => setters.SetProperty(printer => printer.IsDefault, printer => printer.Id == id),
            cancellationToken);
    }
}
