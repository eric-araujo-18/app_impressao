using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace LabelStudio.Application.Services;

/// <summary>Impressoras configuradas pelo usuário.</summary>
public interface IPrinterConfigurationService
{
    /// <summary>Disparado quando impressoras são incluídas, alteradas, excluídas ou a padrão muda.</summary>
    event EventHandler? Changed;

    Task<IReadOnlyList<PrinterConfiguration>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Impressora padrão; se nenhuma estiver marcada, a primeira da lista.</summary>
    Task<PrinterConfiguration?> GetDefaultAsync(CancellationToken cancellationToken = default);

    Task<OperationResult<PrinterConfiguration>> SaveAsync(PrinterConfiguration printer, CancellationToken cancellationToken = default);

    Task DeleteAsync(int id, CancellationToken cancellationToken = default);

    Task SetDefaultAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Configuração inicial recomendada para uma fila encontrada no Windows.</summary>
    PrinterConfiguration CreateFromQueue(DiscoveredPrinter queue);

    /// <summary>
    /// Garante uma configuração utilizável na primeira execução: o simulador e, se houver, a impressora térmica reconhecida.
    /// </summary>
    /// <returns>A impressora reconhecida e adicionada automaticamente, ou nulo.</returns>
    Task<PrinterConfiguration?> EnsureInitialPrintersAsync(CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IPrinterConfigurationService"/>
public sealed class PrinterConfigurationService(
    IPrinterConfigurationRepository repository,
    IPrinterModelCatalog catalog,
    IPrinterDiscovery discovery,
    IWindowsDriverPrinter windowsDriver,
    TimeProvider clock,
    ILogger<PrinterConfigurationService> logger) : IPrinterConfigurationService
{
    /// <summary>Modelo usado pelo simulador inicial.</summary>
    public const string ReferenceProfileId = "elgin-l42-pro-full";

    public const string SimulatorName = "Simulador (Elgin L42 Pro Full)";

    public event EventHandler? Changed;

    public Task<IReadOnlyList<PrinterConfiguration>> GetAllAsync(CancellationToken cancellationToken = default) =>
        repository.GetAllAsync(cancellationToken);

    public async Task<PrinterConfiguration?> GetDefaultAsync(CancellationToken cancellationToken = default)
    {
        var printers = await repository.GetAllAsync(cancellationToken);
        return printers.FirstOrDefault(printer => printer.IsDefault) ?? (printers.Count > 0 ? printers[0] : null);
    }

    public async Task<OperationResult<PrinterConfiguration>> SaveAsync(
        PrinterConfiguration printer,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(printer);
        printer.Name = printer.Name.Trim();
        printer.Host = printer.Host.Trim();
        var issues = PrinterConfigurationValidator.Validate(printer, catalog.Get(printer.ProfileId).Profile);
        if (issues.HasErrors())
        {
            return Operation.Failure<PrinterConfiguration>(issues);
        }

        var existing = await repository.GetAllAsync(cancellationToken);
        if (existing.Any(other => other.Id != printer.Id && string.Equals(other.Name, printer.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return Operation.Failure<PrinterConfiguration>("printer.name.duplicate", "Já existe uma impressora com esse nome.");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        if (printer.Id == 0)
        {
            printer.CreatedAtUtc = now;
            printer.IsDefault = printer.IsDefault || existing.Count == 0;
        }

        printer.UpdatedAtUtc = now;
        await repository.SaveAsync(printer, cancellationToken);
        if (printer.IsDefault)
        {
            await repository.SetDefaultAsync(printer.Id, cancellationToken);
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return Operation.Success(printer);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        await repository.DeleteAsync(id, cancellationToken);
        var remaining = await repository.GetAllAsync(cancellationToken);
        if (remaining.Count > 0 && !remaining.Any(printer => printer.IsDefault))
        {
            await repository.SetDefaultAsync(remaining[0].Id, cancellationToken);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task SetDefaultAsync(int id, CancellationToken cancellationToken = default)
    {
        await repository.SetDefaultAsync(id, cancellationToken);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public PrinterConfiguration CreateFromQueue(DiscoveredPrinter queue)
    {
        ArgumentNullException.ThrowIfNull(queue);
        var profile = catalog.Get(queue.SuggestedProfileId).Profile;
        var language = profile.PreferredLanguage.Language;
        var dpi = profile.Resolutions.Count > 0 ? profile.Resolutions[0].Resolution.Dpi : PrintResolution.Dpi203.Dpi;
        if (windowsDriver.GetInfo(queue.QueueName) is { } info
            && (profile.Resolutions.Count == 0 || profile.FindResolution(info.Dpi) is not null))
        {
            dpi = info.Dpi;
        }

        return new PrinterConfiguration
        {
            Name = queue.QueueName.Length > PrinterConfiguration.NameMaxLength
                ? queue.QueueName[..PrinterConfiguration.NameMaxLength]
                : queue.QueueName,
            ProfileId = profile.Id,
            ConnectionKind = PrinterConnectionKind.WindowsQueue,
            QueueName = queue.QueueName,
            Language = language,
            Dpi = dpi,
        };
    }

    public async Task<PrinterConfiguration?> EnsureInitialPrintersAsync(CancellationToken cancellationToken = default)
    {
        if ((await repository.GetAllAsync(cancellationToken)).Count > 0)
        {
            return null;
        }

        var profile = catalog.Get(ReferenceProfileId).Profile;
        await SaveAsync(
            new PrinterConfiguration
            {
                Name = SimulatorName,
                ProfileId = profile.Id,
                ConnectionKind = PrinterConnectionKind.Simulation,
                Language = profile.PreferredLanguage.Language,
                Dpi = profile.Resolutions[0].Resolution.Dpi,
                IsDefault = true,
            },
            cancellationToken);

        return await AddRecognizedPrinterAsync(cancellationToken);
    }

    private async Task<PrinterConfiguration?> AddRecognizedPrinterAsync(CancellationToken cancellationToken)
    {
        try
        {
            var queues = await discovery.FindQueuesAsync(cancellationToken);
            var known = queues.FirstOrDefault(queue => queue.IsKnownModel);
            if (known is null)
            {
                return null;
            }

            var printer = CreateFromQueue(known);
            printer.IsDefault = true;
            var result = await SaveAsync(printer, cancellationToken);
            return result.Value;
        }
        catch (PrinterCommunicationException exception)
        {
            // A detecção é uma conveniência: sem ela o usuário ainda pode adicionar a impressora manualmente.
            logger.LogWarning(exception, "Não foi possível consultar as impressoras do Windows na primeira execução.");
            return null;
        }
    }
}
