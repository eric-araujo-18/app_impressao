using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Services;
using LabelStudio.Application.UseCases;
using LabelStudio.Desktop.Services;
using LabelStudio.Domain.Entities;

namespace LabelStudio.Desktop.ViewModels;

/// <summary>Tela inicial: atalhos, números do cadastro, impressora em uso e últimas impressões.</summary>
public sealed partial class HomeViewModel(
    GetDashboardUseCase dashboard,
    IPrinterModelCatalog catalog,
    ISettingsService settings,
    EditorLoader loader,
    NavigationService navigation,
    ThumbnailCache thumbnails,
    DraftKeeper drafts) : PageViewModel
{
    [ObservableProperty]
    public partial int ProductCount { get; private set; }

    [ObservableProperty]
    public partial int TemplateCount { get; private set; }

    [ObservableProperty]
    public partial string PrinterName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string PrinterDetails { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSimulator { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<HistoryItem> RecentPrints { get; private set; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<TemplateCard> Templates { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsLoaded { get; private set; }

    /// <summary>Verdadeiro quando há uma etiqueta da sessão anterior para continuar.</summary>
    public bool CanContinue => drafts.WasRestored;

    public override async Task ActivateAsync()
    {
        var summary = await dashboard.ExecuteAsync();
        ProductCount = summary.ProductCount;
        TemplateCount = summary.TemplateCount;
        ShowPrinter(summary.DefaultPrinter);
        RecentPrints = [.. summary.RecentPrints.Select(entry => new HistoryItem(entry))];
        Templates = [.. summary.RecentTemplates.Select(template => new TemplateCard(template, settings.Current.Unit))];
        IsLoaded = true;
        foreach (var card in Templates)
        {
            card.Thumbnail = await thumbnails.GetAsync(card.Template);
        }
    }

    [RelayCommand]
    private async Task NewLabelAsync() => await loader.NewLabelAsync();

    [RelayCommand]
    private void ContinueLabel() => navigation.GoTo(AppPage.Editor);

    [RelayCommand]
    private async Task OpenTemplateAsync(TemplateCard card) => await loader.OpenTemplateAsync(card.Template.Id);

    [RelayCommand]
    private void Open(AppPage page) => navigation.GoTo(page);

    private void ShowPrinter(PrinterConfiguration? printer)
    {
        IsSimulator = printer?.IsSimulation == true;
        PrinterName = printer?.Name ?? "Nenhuma impressora";
        PrinterDetails = printer is null
            ? "Adicione uma impressora para começar a imprimir."
            : IsSimulator
                ? "Nada é impresso: o resultado é gravado em arquivos."
                : $"{catalog.Get(printer.ProfileId).Profile.DisplayName} · {printer.Dpi} dpi";
    }
}
