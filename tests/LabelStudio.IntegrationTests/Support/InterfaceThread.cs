using System.Collections.Concurrent;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace LabelStudio.IntegrationTests.Support;

/// <summary>
/// Recursos de um aplicativo carregados uma única vez, em uma linha própria e em uma área de trabalho oculta: as janelas são
/// criadas e desenhadas de verdade, mas nada aparece na tela de quem executa os testes.
/// </summary>
public abstract class InterfaceThread : IDisposable
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(90);

    private readonly ConcurrentQueue<string> _problems = new();
    private readonly Dispatcher _dispatcher;
    private readonly Thread _thread;

    protected InterfaceThread()
    {
        TaskScheduler.UnobservedTaskException += OnUnobservedException;
        var ready = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "Interface" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _dispatcher = ready.Task.GetAwaiter().GetResult();
    }

    /// <summary>Abre o aplicativo, executa o teste, fecha tudo e falha se algo tiver dado errado no caminho.</summary>
    protected async Task RunAsync<TApp>(Func<Task<TApp>> start, Func<TApp, Task> test)
        where TApp : RunningWindow
    {
        _problems.Clear();
        var operation = _dispatcher.InvokeAsync(async () =>
        {
            var app = await start();
            try
            {
                await test(app);
                await app.IdleAsync();
                if (app.UnexpectedFailures.Count > 0)
                {
                    _problems.Enqueue(
                        $"O aplicativo mostrou {app.UnexpectedFailures.Count} aviso(s) de falha inesperada. Registro:{Environment.NewLine}{app.ReadLog()}");
                }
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
        GC.SuppressFinalize(this);
    }

    /// <summary>Cria o aplicativo com os estilos e modelos dele, sem abrir nenhuma janela.</summary>
    protected abstract System.Windows.Application CreateApplication();

    private void OnUnobservedException(object? sender, UnobservedTaskExceptionEventArgs e) =>
        _problems.Enqueue($"Falha em segundo plano: {e.Exception}");

    private void Run(TaskCompletionSource<Dispatcher> ready)
    {
        try
        {
            // Precisa vir antes de qualquer janela: depois disso o Windows não deixa a linha mudar de área de trabalho.
            HiddenDesktop.Enter();
            WatchBindings();
            DesktopApplication.UsePortuguese();
            var application = CreateApplication();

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
