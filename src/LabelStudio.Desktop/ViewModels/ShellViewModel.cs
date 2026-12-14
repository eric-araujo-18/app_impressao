using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Application.Services;
using LabelStudio.Application.UseCases;
using LabelStudio.Desktop.Services;
using LabelStudio.Desktop.ViewModels.Dialogs;
using LabelStudio.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LabelStudio.Desktop.ViewModels;

/// <summary>Item da navegação lateral.</summary>
public sealed partial class NavigationItem(AppPage page, string title, string glyph) : ObservableObject
{
    public AppPage Page => page;

    public string Title => title;

    public string Glyph => glyph;

    /// <summary>Atalho mostrado na dica do item.</summary>
    public string Hint => $"{title} (Alt+{(int)page + 1})";

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => title;
}

/// <summary>Situação da abertura do aplicativo.</summary>
public enum StartupStage
{
    Loading,
    Ready,
    Failed,
}

/// <summary>Janela principal: navegação, abertura dos dados, diálogos e avisos.</summary>
public sealed partial class ShellViewModel : ObservableObject
{
    private readonly IServiceProvider _services;
    private readonly ISettingsService _settings;
    private readonly IDataLocation _location;
    private readonly AppLifetime _lifetime;
    private readonly ThemeService _theme;
    private readonly ErrorReporter _errors;
    private readonly ILogger<ShellViewModel> _logger;
    private readonly Dictionary<AppPage, PageViewModel> _pages = [];

    public ShellViewModel(
        IServiceProvider services,
        ISettingsService settings,
        IDataLocation location,
        NavigationService navigation,
        DialogService dialogs,
        NotificationService notifications,
        AppLifetime lifetime,
        ThemeService theme,
        ErrorReporter errors,
        ILogger<ShellViewModel> logger)
    {
        _services = services;
        _settings = settings;
        _location = location;
        _lifetime = lifetime;
        _theme = theme;
        _errors = errors;
        _logger = logger;
        Dialogs = dialogs;
        Notifications = notifications;
        navigation.Requested += (_, page) => Navigate(page);
    }

    public DialogService Dialogs { get; }

    public NotificationService Notifications { get; }

    public IReadOnlyList<NavigationItem> Items { get; } =
    [
        new(AppPage.Home, "Início", ""),
        new(AppPage.Editor, "Criar etiqueta", ""),
        new(AppPage.Products, "Produtos", ""),
        new(AppPage.Templates, "Modelos salvos", ""),
        new(AppPage.History, "Histórico", ""),
        new(AppPage.Printers, "Impressoras", ""),
        new(AppPage.Settings, "Configurações", ""),
    ];

    [ObservableProperty]
    public partial PageViewModel? CurrentPage { get; private set; }

    [ObservableProperty]
    public partial StartupStage Stage { get; private set; }

    [ObservableProperty]
    public partial string StartupError { get; private set; } = string.Empty;

    /// <summary>Oferece voltar à pasta padrão quando a escolhida pelo usuário não está acessível.</summary>
    [ObservableProperty]
    public partial bool CanUseDefaultFolder { get; private set; }

    [ObservableProperty]
    public partial LengthUnit Unit { get; private set; }

    /// <summary>Abre o banco de dados e mostra a tela inicial.</summary>
    public async Task StartAsync()
    {
        try
        {
            var startup = _services.GetRequiredService<StartupUseCase>();

            // A montagem do modelo do EF Core leva alguns décimos de segundo: fora da linha da interface a janela não trava.
            var report = await Task.Run(() => startup.ExecuteAsync());
            ApplySettings();
            _settings.Changed += (_, _) => ApplySettings();
            await _services.GetRequiredService<PrinterSelection>().RefreshAsync();
            await _services.GetRequiredService<DraftKeeper>().LoadAsync();
            Stage = StartupStage.Ready;
            Navigate(AppPage.Home);
            Announce(report);
        }
        catch (Exception exception)
        {
            _logger.LogCritical(exception, "O aplicativo não pôde ser aberto.");
            StartupError = exception is DataStoreException
                ? exception.Message
                : "Não foi possível abrir os dados do aplicativo. Os detalhes foram gravados no registro.";
            CanUseDefaultFolder = _location.IsMissing;
            Stage = StartupStage.Failed;
        }
    }

    /// <summary>Encaminha um atalho de teclado.</summary>
    /// <returns>Verdadeiro quando o atalho foi usado.</returns>
    public bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if (Stage != StartupStage.Ready || Dialogs.Open.Count > 0)
        {
            return false;
        }

        if (modifiers == ModifierKeys.Alt && key is >= Key.D1 and <= Key.D7)
        {
            Navigate((AppPage)(key - Key.D1));
            return true;
        }

        switch (key, modifiers)
        {
            case (Key.F1, ModifierKeys.None):
                ShowShortcutsCommand.Execute(null);
                return true;
            case (Key.N, ModifierKeys.Control):
                NewLabelCommand.Execute(null);
                return true;
            default:
                return CurrentPage?.HandleShortcut(key, modifiers) == true;
        }
    }

    [RelayCommand]
    private void Navigate(AppPage page)
    {
        if (Stage != StartupStage.Ready)
        {
            return;
        }

        if (!_pages.TryGetValue(page, out var target))
        {
            target = CreatePage(page);
            _pages.Add(page, target);
        }

        foreach (var item in Items)
        {
            item.IsCurrent = item.Page == page;
        }

        CurrentPage = target;
        _ = ActivateAsync(target);
    }

    [RelayCommand]
    private async Task NewLabelAsync() => await _services.GetRequiredService<EditorLoader>().NewLabelAsync();

    [RelayCommand]
    private async Task ShowShortcutsAsync() => await Dialogs.ShowAsync(new ShortcutsDialogViewModel());

    [RelayCommand]
    private void Retry() => _lifetime.Restart();

    [RelayCommand]
    private void UseDefaultFolder()
    {
        _location.ResetToDefault();
        _lifetime.Restart();
    }

    [RelayCommand]
    private void OpenLogs() => AppLifetime.OpenPath(_location.LogsDirectory);

    private void ApplySettings()
    {
        Unit = _settings.Current.Unit;
        _theme.Apply(_settings.Current.Theme);
    }

    private async Task ActivateAsync(PageViewModel page)
    {
        try
        {
            await page.ActivateAsync();
        }
        catch (Exception exception)
        {
            _errors.Report(exception, $"Falha ao abrir a tela {page.GetType().Name}.");
        }
    }

    private PageViewModel CreatePage(AppPage page) => page switch
    {
        AppPage.Home => _services.GetRequiredService<HomeViewModel>(),
        AppPage.Editor => _services.GetRequiredService<EditorViewModel>(),
        AppPage.Products => _services.GetRequiredService<ProductsViewModel>(),
        AppPage.Templates => _services.GetRequiredService<TemplatesViewModel>(),
        AppPage.History => _services.GetRequiredService<HistoryViewModel>(),
        AppPage.Printers => _services.GetRequiredService<PrintersViewModel>(),
        AppPage.Settings => _services.GetRequiredService<SettingsViewModel>(),
        _ => throw new ArgumentOutOfRangeException(nameof(page), page, "Tela desconhecida."),
    };

    private void Announce(StartupReport report)
    {
        if (report.Database.State == DatabaseStartupState.Recovered)
        {
            _ = Dialogs.AlertAsync(
                "Os dados foram recriados",
                "O arquivo de dados estava danificado e não pôde ser aberto. Ele foi preservado em "
                    + $"{report.Database.PreservedFile} e um novo foi criado. Se você tiver uma cópia de segurança, restaure-a em Configurações.");
        }
        else if (report.DetectedPrinter is { } printer)
        {
            Notifications.ShowSuccess(
                $"A impressora {printer.Name} foi reconhecida e já está selecionada.",
                "Conferir",
                () => Navigate(AppPage.Printers));
        }
    }
}
