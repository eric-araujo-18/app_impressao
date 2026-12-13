using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Printing;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>Histórico dos envios para impressão.</summary>
public interface IPrintHistoryService
{
    /// <summary>Disparado quando um envio é registrado ou registros são excluídos.</summary>
    event EventHandler? Changed;

    Task<IReadOnlyList<PrintHistoryEntry>> SearchAsync(string? text, int limit, CancellationToken cancellationToken = default);

    /// <summary>Registra o resultado de um envio.</summary>
    Task RecordAsync(PrintPlan plan, PrintResult result, CancellationToken cancellationToken = default);

    Task DeleteAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default);

    Task ClearAsync(CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IPrintHistoryService"/>
public sealed class PrintHistoryService(IPrintHistoryRepository repository, TimeProvider clock) : IPrintHistoryService
{
    private const int MaxListedProducts = 100;

    public event EventHandler? Changed;

    public Task<IReadOnlyList<PrintHistoryEntry>> SearchAsync(
        string? text,
        int limit,
        CancellationToken cancellationToken = default) =>
        repository.SearchAsync(text, limit, cancellationToken);

    public async Task RecordAsync(PrintPlan plan, PrintResult result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(result);
        var entry = new PrintHistoryEntry
        {
            RequestedAtUtc = clock.GetUtcNow().UtcDateTime,
            PrinterName = plan.Printer.Name,
            PrinterModel = plan.Profile.DisplayName,
            Connection = plan.Printer.DescribeConnection(),
            Language = plan.Printer.Language,
            TemplateName = plan.Document.Name,
            Products = DescribeProducts(plan.Document),
            LabelsPerComposition = plan.Document.Composition.Count,
            Copies = plan.Settings.Copies,
            TotalLabels = plan.TotalLabels,
            Settings = DescribeSettings(plan),
            DocumentJson = LabelDocumentSerializer.Serialize(plan.Document),
            Outcome = result.Outcome,
            ResultMessage = result.Message,
            JobReference = result.Reference,
        };
        await repository.AddAsync(entry, cancellationToken);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task DeleteAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default)
    {
        await repository.DeleteAsync(ids, cancellationToken);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await repository.ClearAsync(cancellationToken);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static string DescribeProducts(LabelDocument document)
    {
        var isRepeated = document.Composition.ContentMode == ContentMode.Repeat;
        var groups = (isRepeated ? document.Contents.Take(1) : document.Contents)
            .GroupBy(content => content.Describe())
            .Select(group => (Description: group.Key, Count: isRepeated ? document.Composition.Count : group.Count()))
            .ToList();
        var lines = groups
            .Take(MaxListedProducts)
            .Select(group => group.Count > 1 ? $"{group.Description} ({group.Count}×)" : group.Description)
            .ToList();
        if (groups.Count > MaxListedProducts)
        {
            lines.Add($"… e mais {groups.Count - MaxListedProducts}");
        }

        return string.Join(Environment.NewLine, lines);
    }

    private static string DescribeSettings(PrintPlan plan)
    {
        var size = Domain.Services.MeasurementText.Size(plan.Document.LabelSize.Width, plan.Document.LabelSize.Height);
        var arrangement = plan.Document.Composition switch
        {
            { Count: 1 } => "1 por vez",
            { Arrangement: LabelArrangement.SideBySide } composition => $"{composition.Count} lado a lado",
            var composition => $"{composition.Count} uma abaixo da outra",
        };
        var language = plan.Printer.Language == PrinterLanguage.WindowsDriver ? "driver do Windows" : plan.Printer.Language.ToString().ToUpperInvariant();
        return $"{size}; {arrangement}; {plan.Scene.Resolution}; {language}; {plan.Settings.Describe()}";
    }
}
