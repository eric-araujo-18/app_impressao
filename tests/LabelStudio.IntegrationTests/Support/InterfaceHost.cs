using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using LabelStudio.Desktop;

namespace LabelStudio.IntegrationTests.Support;

/// <summary>Testes que abrem a interface. Rodam um de cada vez, pois o WPF aceita um único aplicativo por processo.</summary>
[CollectionDefinition(Name)]
public sealed class InterfaceGroup : ICollectionFixture<InterfaceHost>
{
    public const string Name = "Interface";
}

/// <summary>
/// Recursos do aplicativo carregados uma única vez, em uma linha própria e em uma área de trabalho oculta: as janelas são
/// criadas e desenhadas de verdade, mas nada aparece na tela de quem executa os testes.
/// </summary>
public sealed class InterfaceHost : IDisposable
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(90);

    private readonly ConcurrentQueue<string> _problems = new();
    private readonly Dispatcher _dispatcher;
    private readonly Thread _thread;

    public InterfaceHost()
    {
        TaskScheduler.UnobservedTaskException += OnUnobservedException;
        var ready = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "Interface" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _dispatcher = ready.Task.GetAwaiter().GetResult();
    }

    /// <summary>Abre o aplicativo em uma pasta de dados nova, executa o teste e fecha tudo.</summary>
    internal async Task RunAsync(Func<RunningApp, Task> test)
    {
        using var folder = new TemporaryFolder();
        await RunAsync(folder, test);
    }

    /// <summary>Abre o aplicativo em uma pasta já existente, como em uma nova execução.</summary>
    internal async Task RunAsync(TemporaryFolder folder, Func<RunningApp, Task> test, Action<VirtualEquipment>? prepare = null)
    {
        _problems.Clear();
        var operation = _dispatcher.InvokeAsync(async () =>
        {
            var app = await RunningApp.StartAsync(folder.Path, prepare);
            try
            {
                await test(app);
                await app.IdleAsync();
            }
            finally
            {
                await app.CloseAsync();
            }

            // Falhas em tarefas que ninguém aguardou só são informadas quando o coletor as encontra.
            GC.Collect();
            GC.WaitForPendingFinalizers();
        });
        await operation.Task.Unwrap().WaitAsync(TestTimeout, TestContext.Current.CancellationToken);
        Assert.True(_problems.IsEmpty, string.Join(Environment.NewLine, _problems));
    }

    /// <summary>Executa na linha da interface algo que não precisa do aplicativo aberto.</summary>
    internal Task RunInInterfaceAsync(Func<Task> action) =>
        _dispatcher.InvokeAsync(action).Task.Unwrap().WaitAsync(TestTimeout, TestContext.Current.CancellationToken);

    public void Dispose()
    {
        TaskScheduler.UnobservedTaskException -= OnUnobservedException;
        _dispatcher.InvokeShutdown();
        _thread.Join(TimeSpan.FromSeconds(10));
    }

    private void OnUnobservedException(object? sender, UnobservedTaskExceptionEventArgs e) =>
        _problems.Enqueue($"Falha em segundo plano: {e.Exception}");

    private void Run(TaskCompletionSource<Dispatcher> ready)
    {
        try
        {
            // Precisa vir antes de qualquer janela: depois disso o Windows não deixa a linha mudar de área de trabalho.
            HiddenDesktop.Enter();
            WatchBindings();
            App.UsePortuguese();
            var application = new App();
            application.InitializeComponent();

            // O aplicativo termina com a janela principal; aqui ele continua para o teste seguinte.
            application.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            application.DispatcherUnhandledException += (_, e) =>
            {
                _problems.Enqueue($"Exceção não tratada: {e.Exception}");
                e.Handled = true;
            };
        }
        catch (Exception exception)
        {
            ready.SetException(exception);
            return;
        }

        ready.SetResult(Dispatcher.CurrentDispatcher);
        Dispatcher.Run();
    }

    /// <summary>No WPF, um vínculo ou recurso errado não falha: só deixa um aviso no rastreamento.</summary>
    private void WatchBindings()
    {
        PresentationTraceSources.Refresh();
        var listener = new ProblemListener(_problems);
        foreach (var source in new[] { PresentationTraceSources.DataBindingSource, PresentationTraceSources.ResourceDictionarySource })
        {
            source.Listeners.Add(listener);
            source.Switch.Level = SourceLevels.Warning;
        }
    }

    private sealed class ProblemListener(ConcurrentQueue<string> problems) : TraceListener
    {
        public override void Write(string? message)
        {
            // Só traz a origem e o número do aviso; o texto vem em WriteLine.
        }

        public override void WriteLine(string? message) => problems.Enqueue($"WPF: {message}");
    }
}
