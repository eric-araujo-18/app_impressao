using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Printing;
using LabelStudio.Application.Scenes;
using LabelStudio.Application.UseCases;
using LabelStudio.Desktop.Services;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.ViewModels.Dialogs;

/// <summary>Linha do resumo da impressão.</summary>
public sealed record PrintDetail(string Label, string Value)
{
    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"{Label}: {Value}";
}

/// <summary>
/// Visualização de impressão: mostra os pontos exatos de cada formulário, os problemas encontrados e, se o usuário quiser, os
/// comandos. O plano exibido é o mesmo objeto enviado à impressora.
/// </summary>
public sealed partial class PrintPreviewDialogViewModel : DialogViewModel<PrintResult>
{
    private static readonly FileFilter PngFilter = new("Imagem PNG", ".png");
    private static readonly FileFilter PdfFilter = new("Documento PDF", ".pdf");
    private static readonly FileFilter CommandsFilter = new("Comandos da impressora", ".prn");

    private readonly Func<PrintOptions, PrintPlan> _createPlan;
    private readonly IPrinterService _printerService;
    private readonly ILabelRasterizer _rasterizer;
    private readonly ExportLabelUseCase _export;
    private readonly IFilePicker _files;
    private readonly NotificationService _notifications;
    private readonly ErrorReporter _errors;
    private readonly DispatcherTimer _timer;
    private PrintOptions _options;
    private int _planVersion;

    public PrintPreviewDialogViewModel(
        Func<PrintOptions, PrintPlan> createPlan,
        PrintOptions options,
        IPrinterService printerService,
        ILabelRasterizer rasterizer,
        ExportLabelUseCase export,
        IFilePicker files,
        NotificationService notifications,
        ErrorReporter errors)
    {
        _createPlan = createPlan;
        _options = options;
        _printerService = printerService;
        _rasterizer = rasterizer;
        _export = export;
        _files = files;
        _notifications = notifications;
        _errors = errors;
        Copies = options.Copies;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += async (_, _) =>
        {
            _timer.Stop();
            await PlanAsync();
        };
        _ = PlanAsync();
    }

    public override string Title => "Visualização de impressão";

    public override double Width => 1120;

    public override bool IsTall => true;

    public ObservableCollection<ValidationIssue> Issues { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PrintCommand), nameof(ExportPngCommand), nameof(ExportPdfCommand), nameof(ExportCommandsCommand))]
    public partial PrintPlan? Plan { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<PrintDetail> Details { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PrintCommand))]
    public partial bool IsSending { get; private set; }

    /// <summary>Motivo de o último envio ter falhado, para que o usuário corrija e tente de novo sem sair daqui.</summary>
    [ObservableProperty]
    public partial string Failure { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial double? Copies { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageText))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand), nameof(NextPageCommand))]
    public partial int PageIndex { get; private set; }

    [ObservableProperty]
    public partial ScenePage? Page { get; private set; }

    [ObservableProperty]
    public partial MonochromeBitmap? Raster { get; private set; }

    /// <summary>Comandos em formato legível; gerados apenas quando o usuário abre a seção.</summary>
    [ObservableProperty]
    public partial string Commands { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsCommandListOpen { get; set; }

    public PrintResolution Resolution => Plan?.Scene.Resolution ?? PrintResolution.Dpi203;

    public int PageCount => Plan?.Scene.Pages.Count ?? 0;

    public bool HasManyPages => PageCount > 1;

    public string PageText => $"{PageIndex + 1} de {PageCount}";

    public bool IsSimulation => Plan?.Printer.IsSimulation == true;

    public string PrintText
    {
        get
        {
            if (Plan is null)
            {
                return "Imprimir";
            }

            var labels = Plan.TotalLabels == 1 ? "1 etiqueta" : $"{Plan.TotalLabels:N0} etiquetas";
            return $"{(IsSimulation ? "Simular" : "Imprimir")} {labels}";
        }
    }

    /// <summary>Durante o envio a janela permanece aberta, para que o resultado seja sempre informado.</summary>
    public override void Cancel()
    {
        if (!IsSending)
        {
            base.Cancel();
        }
    }

    partial void OnCopiesChanged(double? value)
    {
        if (value is { } copies && _timer is not null)
        {
            _options = _options with { Copies = (int)copies };
            _timer.Stop();
            _timer.Start();
        }
    }

    partial void OnIsCommandListOpenChanged(bool value) => _ = LoadCommandsAsync();

    [RelayCommand(CanExecute = nameof(CanGoToPreviousPage))]
    private void PreviousPage() => ShowPage(PageIndex - 1);

    private bool CanGoToPreviousPage() => PageIndex > 0;

    [RelayCommand(CanExecute = nameof(CanGoToNextPage))]
    private void NextPage() => ShowPage(PageIndex + 1);

    private bool CanGoToNextPage() => PageIndex < PageCount - 1;

    [RelayCommand(CanExecute = nameof(CanPrint))]
    private async Task PrintAsync()
    {
        IsSending = true;
        Failure = string.Empty;
        try
        {
            var plan = Plan!;
            if (plan.Settings.Copies != _options.Copies)
            {
                // A quantidade acabou de ser alterada e o plano ainda não acompanhou.
                _timer.Stop();
                await PlanAsync();
                plan = Plan!;
            }

            var result = await _printerService.PrintAsync(plan);
            if (result.Succeeded)
            {
                Close(result);
            }
            else
            {
                Failure = result.Message;
            }
        }
        finally
        {
            IsSending = false;
        }
    }

    private bool CanPrint() => Plan is { CanPrint: true } && !IsSending;

    private bool HasPages() => PageCount > 0;

    [RelayCommand(CanExecute = nameof(HasPages))]
    private Task ExportPngAsync() => ExportAsync(PngFilter, async (plan, path) =>
    {
        var files = await _export.SavePngAsync(plan, path);
        return files.Count == 1 ? path : Path.GetDirectoryName(path)!;
    });

    [RelayCommand(CanExecute = nameof(HasPages))]
    private Task ExportPdfAsync() => ExportAsync(PdfFilter, async (plan, path) =>
    {
        await _export.SavePdfAsync(plan, path);
        return path;
    });

    [RelayCommand(CanExecute = nameof(HasNativeCommands))]
    private Task ExportCommandsAsync() => ExportAsync(CommandsFilter, async (plan, path) =>
    {
        await _export.SaveCommandsAsync(plan, path);
        return Path.GetDirectoryName(path)!;
    });

    private bool HasNativeCommands() => HasPages() && Plan!.Printer.Language != PrinterLanguage.WindowsDriver;

    private async Task ExportAsync(FileFilter filter, Func<PrintPlan, string, Task<string>> save)
    {
        var plan = Plan!;
        if (_files.PickFileToSave("Salvar etiqueta", plan.Document.Name, filter) is not { } path)
        {
            return;
        }

        var target = await save(plan, path);
        _notifications.ShowSuccess($"Arquivo salvo: {Path.GetFileName(path)}", "Abrir", () => AppLifetime.OpenPath(target));
    }

    private async Task PlanAsync()
    {
        var version = ++_planVersion;
        var options = _options;
        try
        {
            var plan = await Task.Run(() => _createPlan(options));
            if (version == _planVersion)
            {
                Show(plan);
            }
        }
        catch (Exception exception)
        {
            _errors.Report(exception, "Falha ao planejar a impressão.");
        }
    }

    private void Show(PrintPlan plan)
    {
        Plan = plan;
        Details = CreateDetails(plan);
        Issues.Clear();
        foreach (var issue in plan.Issues.OrderByDescending(issue => issue.Severity))
        {
            Issues.Add(issue);
        }

        OnPropertyChanged(nameof(Resolution));
        OnPropertyChanged(nameof(PageCount));
        OnPropertyChanged(nameof(HasManyPages));
        OnPropertyChanged(nameof(IsSimulation));
        OnPropertyChanged(nameof(PrintText));
        ShowPage(Math.Clamp(PageIndex, 0, Math.Max(0, PageCount - 1)));
        _ = LoadCommandsAsync();
    }

    private void ShowPage(int index)
    {
        PageIndex = index;
        Page = index < PageCount ? Plan!.Scene.Pages[index] : null;
        Raster = Page is null ? null : _rasterizer.Rasterize(Page);
        OnPropertyChanged(nameof(PageText));
        PreviousPageCommand.NotifyCanExecuteChanged();
        NextPageCommand.NotifyCanExecuteChanged();
    }

    private async Task LoadCommandsAsync()
    {
        if (!IsCommandListOpen || Plan is not { } plan)
        {
            return;
        }

        var listing = await Task.Run(() => _printerService.GenerateCommands(plan)?.Listing);
        if (ReferenceEquals(plan, Plan))
        {
            Commands = listing ?? "Esta impressora usa o driver do Windows: a etiqueta é entregue como imagem e não há comandos para mostrar.";
        }
    }

    private static List<PrintDetail> CreateDetails(PrintPlan plan)
    {
        var document = plan.Document;
        var composition = document.Composition;
        var arrangement = composition switch
        {
            { Count: 1 } => "Uma etiqueta por vez",
            { Arrangement: LabelArrangement.SideBySide } => $"{composition.Count} por vez, lado a lado",
            _ => $"{composition.Count} por vez, uma abaixo da outra",
        };
        List<PrintDetail> details =
        [
            new("Impressora", plan.Printer.Name),
            new("Conexão", plan.Printer.DescribeConnection()),
            new("Linguagem", plan.Printer.Language.ToDisplayName()),
            new("Resolução", $"{plan.Scene.Resolution}"),
            new("Etiqueta", MeasurementText.Size(document.LabelSize.Width, document.LabelSize.Height)),
            new("Disposição", arrangement),
        ];
        if (document.Name.Length > 0)
        {
            details.Add(new("Modelo", document.Name));
        }

        details.AddRange(plan.Settings.Describe().Split("; ").Select(part => part.Split(": ", 2)).Select(parts =>
            parts.Length == 2 ? new PrintDetail(parts[0], Capitalize(parts[1])) : new PrintDetail("Material", parts[0])));
        return details;
    }

    private static string Capitalize(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
