using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Services;
using LabelStudio.Application.UseCases;
using LabelStudio.Desktop.Services;
using LabelStudio.Desktop.ViewModels.Dialogs;
using LabelStudio.Domain.Entities;

namespace LabelStudio.Desktop.ViewModels;

/// <summary>Modelos salvos, em cartões com miniatura.</summary>
public sealed partial class TemplatesViewModel : PageViewModel
{
    private static readonly FileFilter TemplateFilter = new("Modelo do LabelStudio", TemplateFileUseCase.FileExtension);

    private readonly ITemplateService _templates;
    private readonly TemplateFileUseCase _exchange;
    private readonly ISettingsService _settings;
    private readonly EditorLoader _loader;
    private readonly ThumbnailCache _thumbnails;
    private readonly DialogService _dialogs;
    private readonly IFilePicker _files;
    private readonly NotificationService _notifications;
    private IReadOnlyList<TemplateCard> _all = [];

    public TemplatesViewModel(
        ITemplateService templates,
        TemplateFileUseCase exchange,
        ISettingsService settings,
        EditorLoader loader,
        ThumbnailCache thumbnails,
        DialogService dialogs,
        IFilePicker files,
        NotificationService notifications)
    {
        _templates = templates;
        _exchange = exchange;
        _files = files;
        _settings = settings;
        _loader = loader;
        _thumbnails = thumbnails;
        _dialogs = dialogs;
        _notifications = notifications;
        templates.Changed += async (_, _) => await LoadAsync();
    }

    /// <summary>Pede à tela que leve o foco à pesquisa.</summary>
    public event EventHandler? SearchFocusRequested;

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<TemplateCard> Items { get; private set; } = [];

    [ObservableProperty]
    public partial bool IsCatalogEmpty { get; private set; }

    [ObservableProperty]
    public partial bool HasNoMatches { get; private set; }

    public override Task ActivateAsync() => LoadAsync();

    public override bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if (key == Key.F && modifiers == ModifierKeys.Control)
        {
            SearchFocusRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        return false;
    }

    partial void OnSearchTextChanged(string value) => Filter();

    [RelayCommand]
    private async Task NewAsync() => await _loader.NewLabelAsync();

    [RelayCommand]
    private async Task OpenAsync(TemplateCard card) => await _loader.OpenTemplateAsync(card.Template.Id);

    [RelayCommand]
    private async Task DuplicateAsync(TemplateCard card)
    {
        var result = await _templates.DuplicateAsync(card.Template.Id);
        if (result.Succeeded)
        {
            _notifications.ShowSuccess($"\"{result.Value!.Name}\" foi criado.");
        }
        else
        {
            _notifications.ShowError(result.ErrorMessage);
        }
    }

    [RelayCommand]
    private async Task RenameAsync(TemplateCard card) => await _dialogs.ShowAsync(new PromptDialogViewModel(
        "Renomear modelo",
        "Nome do modelo",
        card.Name,
        "Renomear",
        LabelTemplate.NameMaxLength,
        async name => (await _templates.RenameAsync(card.Template.Id, name)).ErrorMessage));

    [RelayCommand]
    private async Task DeleteAsync(TemplateCard card)
    {
        if (await _dialogs.ConfirmAsync(
            "Excluir o modelo?",
            $"\"{card.Name}\" será excluído. Esta ação não pode ser desfeita. Se quiser guardar uma cópia, exporte-o antes.",
            "Excluir",
            isDestructive: true))
        {
            await _templates.DeleteAsync(card.Template.Id);
            _notifications.ShowSuccess("Modelo excluído.");
        }
    }

    [RelayCommand]
    private async Task ExportAsync(TemplateCard card)
    {
        if (_files.PickFileToSave("Exportar modelo", card.Name, TemplateFilter) is { } path)
        {
            await TemplateFileUseCase.ExportAsync(card.Template, path);
            _notifications.ShowSuccess("Modelo exportado.", "Abrir pasta", () => AppLifetime.OpenPath(Path.GetDirectoryName(path)!));
        }
    }

    [RelayCommand]
    private async Task ImportAsync()
    {
        if (_files.PickFileToOpen("Importar modelo", TemplateFilter) is not { } path)
        {
            return;
        }

        var result = await _exchange.ImportAsync(path);
        if (result.Succeeded)
        {
            _notifications.ShowSuccess($"\"{result.Value!.Name}\" foi importado.");
        }
        else
        {
            _notifications.ShowError(result.ErrorMessage);
        }
    }

    private async Task LoadAsync()
    {
        var templates = await _templates.GetAllAsync();
        _all = [.. templates.Select(template => new TemplateCard(template, _settings.Current.Unit))];
        Filter();
        foreach (var card in _all)
        {
            card.Thumbnail = await _thumbnails.GetAsync(card.Template);
        }
    }

    private void Filter()
    {
        var comparison = Domain.Services.MeasurementText.Culture.CompareInfo;
        Items =
        [
            .. _all.Where(card => SearchText.Trim() is not { Length: > 0 } text
                || Contains(card.Name, text)
                || Contains(card.Description, text)
                || Contains(card.Summary, text)),
        ];
        IsCatalogEmpty = _all.Count == 0;
        HasNoMatches = _all.Count > 0 && Items.Count == 0;

        // Ignora acentos e maiúsculas, como a pesquisa de produtos.
        bool Contains(string value, string text) => comparison.IndexOf(
            value, text, System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0;
    }
}
