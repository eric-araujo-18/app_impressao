using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Infrastructure.Storage;
using LabelStudio.Presentation.Services;
using LabelStudio.Presentation.ViewModels;
using LabelStudio.Presentation.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LabelStudio.Presentation;

/// <summary>Abertura, janela principal, erros inesperados e encerramento, iguais nos aplicativos da solução.</summary>
public abstract class DesktopApplication : System.Windows.Application
{
    private static readonly TimeSpan ClosingTimeout = TimeSpan.FromSeconds(2);

    private SingleInstance? _instance;
    private ServiceProvider? _services;

    /// <summary>Um dos nomes de <see cref="SingleInstance"/>; também aparece nas mensagens.</summary>
    protected abstract string AppName { get; }

    /// <summary>Textos, datas e números sempre em português do Brasil, seja qual for o idioma do Windows.</summary>
    public static void UsePortuguese()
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
    public void Open(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        try
        {
            AppLifetime.WaitForPreviousInstance(arguments);
            UsePortuguese();
            var location = new DataLocation();
            _instance = SingleInstance.TryAcquire(AppName, location.DataDirectory);
            if (_instance is null)
            {
                Shutdown();
                return;
            }

            _services = CreateServices(location);
            WatchErrors(
                _services.GetRequiredService<ErrorReporter>(),
                _services.GetRequiredService<ILogger<DesktopApplication>>());
            ShowMainWindow(_services);
        }
        catch (Exception exception)
        {
            // Sem a janela principal não há onde mostrar o erro com mais cuidado.
            MessageBox.Show(
                $"O {AppName} não pôde ser aberto.\n\n{ErrorReporter.Describe(exception)}",
                AppName,
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected abstract ServiceProvider CreateServices(IDataLocation location);

    protected abstract ShellViewModelBase GetShell(IServiceProvider services);

    /// <summary>Última oportunidade de gravar algo, antes de os serviços serem liberados.</summary>
    protected virtual Task SaveBeforeClosingAsync(IServiceProvider services) => Task.CompletedTask;

    protected override void OnExit(ExitEventArgs e)
    {
        var restarts = false;
        if (_services is not null)
        {
            restarts = _services.GetRequiredService<AppLifetime>().IsRestartRequested;
            var services = _services;
            Task.Run(() => SaveBeforeClosingAsync(services)).Wait(ClosingTimeout);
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
        var shell = GetShell(services);
        var window = new ShellWindow(shell);
        theme.Register(window);
        MainWindow = window;
        _instance!.OnActivationRequested(() => Dispatcher.BeginInvoke(() =>
        {
            window.BringToFront();
            _ = shell.OnCalledAsync();
        }));
        window.Show();
        _ = shell.StartAsync();
    }

    /// <summary>Nenhum erro inesperado fecha o programa em silêncio: todos são registrados e, quando possível, avisados.</summary>
    private void WatchErrors(ErrorReporter reporter, ILogger<DesktopApplication> logger)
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
