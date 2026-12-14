using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using LabelStudio.Desktop.Services;
using LabelStudio.Desktop.ViewModels;
using LabelStudio.Desktop.Views;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LabelStudio.Desktop;

/// <summary>Recursos da interface, abertura e encerramento do aplicativo.</summary>
public partial class App : System.Windows.Application
{
    private static readonly TimeSpan DraftTimeout = TimeSpan.FromSeconds(2);

    private SingleInstance? _instance;
    private ServiceProvider? _services;

    /// <summary>Textos, datas e números sempre em português do Brasil, seja qual for o idioma do Windows.</summary>
    internal static void UsePortuguese()
    {
        CultureInfo.DefaultThreadCurrentCulture = MeasurementText.Culture;
        CultureInfo.DefaultThreadCurrentUICulture = MeasurementText.Culture;
        CultureInfo.CurrentCulture = MeasurementText.Culture;
        CultureInfo.CurrentUICulture = MeasurementText.Culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(
            typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(MeasurementText.Culture.IetfLanguageTag)));
    }

    /// <summary>Prepara os serviços e mostra a janela principal.</summary>
    internal void Open(IReadOnlyList<string> arguments)
    {
        try
        {
            AppLifetime.WaitForPreviousInstance(arguments);
            UsePortuguese();
            var location = new DataLocation();
            _instance = SingleInstance.TryAcquire(location.DataDirectory);
            if (_instance is null)
            {
                Shutdown();
                return;
            }

            _services = DesktopServices.Create(location);
            WatchErrors(_services.GetRequiredService<ErrorReporter>(), _services.GetRequiredService<ILogger<App>>());
            ShowMainWindow(_services);
        }
        catch (Exception exception)
        {
            // Sem a janela principal não há onde mostrar o erro com mais cuidado.
            MessageBox.Show(
                $"O LabelStudio não pôde ser aberto.\n\n{ErrorReporter.Describe(exception)}",
                "LabelStudio",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        var restarts = false;
        if (_services is not null)
        {
            restarts = _services.GetRequiredService<AppLifetime>().IsRestartRequested;
            var drafts = _services.GetRequiredService<DraftKeeper>();
            Task.Run(drafts.SaveAsync).Wait(DraftTimeout);
            _services.Dispose();
        }

        _instance?.Dispose();
        base.OnExit(e);
        if (restarts)
        {
            AppLifetime.StartNewProcess();
        }
    }

    private void ShowMainWindow(ServiceProvider services)
    {
        var theme = services.GetRequiredService<ThemeService>();
        theme.Apply(AppTheme.System);
        var shell = services.GetRequiredService<ShellViewModel>();
        var window = new ShellWindow(shell);
        theme.Register(window);
        MainWindow = window;
        _instance!.OnActivationRequested(() => Dispatcher.BeginInvoke(window.BringToFront));
        window.Show();
        _ = shell.StartAsync();
    }

    /// <summary>Nenhum erro inesperado fecha o programa em silêncio: todos são registrados e, quando possível, avisados.</summary>
    private void WatchErrors(ErrorReporter reporter, ILogger<App> logger)
    {
        DispatcherUnhandledException += (_, e) =>
        {
            reporter.Report(e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            logger.LogCritical(e.ExceptionObject as Exception, "Erro fatal.");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            logger.LogError(e.Exception, "Falha em uma tarefa em segundo plano.");
            e.SetObserved();
        };
    }
}
