using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;

namespace LabelStudio.Application.UseCases;

/// <summary>Resumo exibido na tela inicial.</summary>
public sealed record DashboardSummary(
    int ProductCount,
    int TemplateCount,
    PrinterConfiguration? DefaultPrinter,
    IReadOnlyList<PrintHistoryEntry> RecentPrints,
    IReadOnlyList<LabelTemplate> RecentTemplates);

/// <summary>Reúne os números e atalhos da tela inicial.</summary>
public sealed class GetDashboardUseCase(
    ICatalogRepository catalog,
    ILabelTemplateRepository templates,
    IPrintHistoryRepository history,
    IPrinterConfigurationService printers)
{
    private const int RecentPrintLimit = 6;
    private const int RecentTemplateLimit = 4;

    public async Task<DashboardSummary> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        var allTemplates = await templates.GetAllAsync(cancellationToken);
        return new DashboardSummary(
            await catalog.CountAvailableAsync(cancellationToken),
            allTemplates.Count,
            await printers.GetDefaultAsync(cancellationToken),
            await history.SearchAsync(text: null, RecentPrintLimit, cancellationToken),
            [.. allTemplates.OrderByDescending(template => template.UpdatedAtUtc).Take(RecentTemplateLimit)]);
    }
}
