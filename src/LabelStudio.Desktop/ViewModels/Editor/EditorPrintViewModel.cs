using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Editing;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Desktop.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.ViewModels.Editor;

/// <summary>Rodapé do editor: impressora, cópias, problemas encontrados e envio.</summary>
public sealed partial class EditorPrintViewModel : ObservableObject
{
    private static readonly TimeSpan CheckDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>Com milhares de etiquetas diferentes, o mesmo problema pode se repetir em todas.</summary>
    private const int MaxListedIssues = 50;

    private readonly LabelEditingSession _session;
    private readonly IPrinterService _printerService;
    private readonly PrintCoordinator _coordinator;
    private readonly ErrorReporter _errors;
    private readonly DispatcherTimer _timer;
    private int _checkVersion;

    public EditorPrintViewModel(
        LabelEditingSession session,
        IPrinterService printerService,
        PrinterSelection printers,
        PrintCoordinator coordinator,
        ErrorReporter errors)
    {
        _session = session;
        _printerService = printerService;
        _coordinator = coordinator;
        _errors = errors;
        Printers = printers;
        _timer = new DispatcherTimer { Interval = CheckDelay };
        _timer.Tick += async (_, _) =>
        {
            _timer.Stop();
            await CheckAsync();
        };
        session.Changed += (_, _) => ScheduleCheck();
        printers.Changed += (_, _) => ScheduleCheck();
        ScheduleCheck();
    }

    public PrinterSelection Printers { get; }

    /// <summary>Problemas da etiqueta atual na impressora em uso, dos mais graves para os mais leves.</summary>
    public ObservableCollection<ValidationIssue> Issues { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalText))]
    public partial double? Copies { get; set; } = 1;

    [ObservableProperty]
    public partial bool HasErrors { get; private set; }

    [ObservableProperty]
    public partial string IssuesText { get; private set; } = string.Empty;

    /// <summary>Quantos avisos ficaram fora da lista; vazio quando todos estão nela.</summary>
    [ObservableProperty]
    public partial string MoreIssuesText { get; private set; } = string.Empty;

    /// <summary>Lista de problemas aberta sobre o desenho.</summary>
    [ObservableProperty]
    public partial bool IsIssueListOpen { get; set; }

    public string TotalText
    {
        get
        {
            var total = _session.PrintableDocument.LabelsPerCopy * CopyCount;
            return total == 1 ? "1 etiqueta" : $"{total:N0} etiquetas";
        }
    }

    private int CopyCount => (int)(Copies ?? 1);

    partial void OnCopiesChanged(double? value) => ScheduleCheck();

    [RelayCommand]
    private Task PreviewAsync() => _coordinator.ReviewAsync(_session.PrintableDocument, CreateOptions());

    [RelayCommand]
    private Task PrintAsync() => _coordinator.PrintAsync(_session.PrintableDocument, CreateOptions());

    /// <summary>Seleciona no desenho o elemento que causou o problema.</summary>
    [RelayCommand]
    private void ShowIssue(ValidationIssue issue)
    {
        IsIssueListOpen = false;
        if (issue.ContentIndex is { } index)
        {
            _session.ActivateContent(index);
        }

        if (issue.ElementId is { } id)
        {
            _session.Select(id);
        }
    }

    private PrintOptions CreateOptions() => new()
    {
        Copies = CopyCount,
        SpeedIps = _session.Preferences.SpeedIps,
        Darkness = _session.Preferences.Darkness,
    };

    private void ScheduleCheck()
    {
        OnPropertyChanged(nameof(TotalText));
        _timer.Stop();
        _timer.Start();
    }

    /// <summary>Planeja a impressão em segundo plano e mostra o que impede ou prejudica o resultado.</summary>
    private async Task CheckAsync()
    {
        var version = ++_checkVersion;
        if (Printers.Current is not { } printer)
        {
            ShowIssues([]);
            return;
        }

        var document = _session.PrintableDocument;
        var options = CreateOptions();
        var configuration = printer.Clone();
        try
        {
            var plan = await Task.Run(() => _printerService.CreatePlan(document, configuration, options));
            if (version == _checkVersion)
            {
                ShowIssues(plan.Issues);
            }
        }
        catch (Exception exception)
        {
            _errors.Report(exception, "Falha ao conferir a etiqueta.");
        }
    }

    private void ShowIssues(IReadOnlyList<ValidationIssue> issues)
    {
        Issues.Clear();
        foreach (var issue in issues.OrderByDescending(issue => issue.Severity).Take(MaxListedIssues))
        {
            Issues.Add(issue);
        }

        HasErrors = issues.HasErrors();
        IssuesText = (issues.Count, HasErrors) switch
        {
            (0, _) => string.Empty,
            (1, true) => "1 problema",
            (1, false) => "1 aviso",
            (var count, true) => $"{count:N0} problemas",
            (var count, false) => $"{count:N0} avisos",
        };
        MoreIssuesText = issues.Count > MaxListedIssues ? $"E mais {issues.Count - MaxListedIssues:N0}." : string.Empty;
        if (issues.Count == 0)
        {
            IsIssueListOpen = false;
        }
    }
}
