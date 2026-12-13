using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;

namespace LabelStudio.Application.UseCases;

/// <param name="Database">Situação do banco de dados.</param>
/// <param name="DetectedPrinter">Impressora térmica reconhecida e configurada automaticamente na primeira execução.</param>
public sealed record StartupReport(DatabaseStartupResult Database, PrinterConfiguration? DetectedPrinter);

/// <summary>Prepara banco, preferências e impressoras antes da primeira tela ficar disponível.</summary>
public sealed class StartupUseCase(
    IDatabaseInitializer initializer,
    ISettingsService settings,
    IPrinterConfigurationService printers)
{
    public async Task<StartupReport> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var database = await initializer.InitializeAsync(cancellationToken);
        await settings.LoadAsync(cancellationToken);
        var detected = await printers.EnsureInitialPrintersAsync(cancellationToken);
        return new StartupReport(database, detected);
    }
}
