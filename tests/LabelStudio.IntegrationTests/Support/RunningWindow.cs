using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace LabelStudio.IntegrationTests.Support;

/// <summary>Um aplicativo aberto, com a janela principal e todas as camadas. Use somente na linha da interface.</summary>
public abstract class RunningWindow
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(20);

    private readonly ServiceProvider _services;
    private readonly List<string> _failures = [];

    protected RunningWindow(ServiceProvider services, ShellViewModelBase shell)
    {
        _services = services;
        Shell = shell;

        // O aviso de falha inesperada só aparece quando o programa não previu uma exceção: é sempre um defeito, mesmo que o teste não o procure.
        var unexpected = ErrorReporter.Describe(new InvalidOperationException());
        Get<NotificationService>().Items.CollectionChanged += (_, e) =>
            _failures.AddRange(e.NewItems?.OfType<Notification>().Select(item => item.Message).Where(message => message == unexpected) ?? []);
        Get<ThemeService>().Apply(AppTheme.Light);
        Window = new ShellWindow(shell)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            WindowState = WindowState.Normal,
            ShowInTaskbar = false,
            Width = 1360,
            Height = 860,
        };
    }

    public ShellViewModelBase Shell { get; }

    public ShellWindow Window { get; }

    public IReadOnlyList<string> Notifications => [.. Get<NotificationService>().Items.Select(item => item.Message)];

    /// <summary>Avisos de falha inesperada mostrados desde a abertura, inclusive os que já sumiram da tela.</summary>
    public IReadOnlyList<string> UnexpectedFailures => _failures;

    public T Get<T>()
        where T : notnull => _services.GetRequiredService<T>();

    /// <summary>Espera a tela terminar de vincular, medir e desenhar.</summary>
    public async Task IdleAsync()
    {
        await Task.Yield();
        await Window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    public async Task WaitForAsync(Func<bool> condition, string description)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < WaitLimit, $"Não aconteceu no prazo: {description}. Avisos: {string.Join(" | ", Notifications)}");
            await Task.Delay(15);
        }

        await IdleAsync();
    }

    public async Task GoToAsync(Enum page)
    {
        Shell.NavigateCommand.Execute(page);
        await IdleAsync();
        Assert.Equal(page, Assert.Single(Shell.Items, item => item.IsCurrent).Page);
    }

    /// <summary>Espera o diálogo aparecer por cima dos demais.</summary>
    public async Task<T> DialogAsync<T>()
        where T : DialogViewModel
    {
        await WaitForAsync(() => Shell.Dialogs.Open.LastOrDefault() is T, $"abrir {typeof(T).Name}");
        return (T)Shell.Dialogs.Open[^1];
    }

    public Task DialogsClosedAsync() => WaitForAsync(() => Shell.Dialogs.Open.Count == 0, "fechar os diálogos");

    public Task NotificationAsync(string text) =>
        WaitForAsync(() => Notifications.Any(message => message.Contains(text, StringComparison.Ordinal)), $"avisar \"{text}\"");

    /// <summary>Responde à pergunta que estiver aberta.</summary>
    public async Task AnswerAsync(bool confirm)
    {
        var question = await DialogAsync<MessageDialogViewModel>();
        (confirm ? question.ConfirmCommand : question.CancelCommand).Execute(null);
        await WaitForAsync(() => !Shell.Dialogs.Open.Contains(question), "fechar a pergunta");
    }

    /// <summary>Elementos visíveis de um tipo, na ordem da tela.</summary>
    public IEnumerable<T> Find<T>()
        where T : UIElement => Descendants(Window).OfType<T>().Where(element => element.IsVisible);

    /// <summary>Registro do aplicativo, com os detalhes das falhas. A pasta de dados do teste é apagada no fim.</summary>
    public string ReadLog()
    {
        var folder = Get<IDataLocation>().LogsDirectory;
        var text = new StringBuilder();
        foreach (var file in Directory.Exists(folder) ? Directory.GetFiles(folder, "*.log") : [])
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            text.AppendLine(reader.ReadToEnd());
        }

        return text.ToString();
    }

    /// <summary>Falha se a tela tiver algo que um leitor de tela não saiba anunciar.</summary>
    public void AssertAccessible()
    {
        var problems = ScreenReader.FindProblems(Window);
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    public virtual async Task CloseAsync()
    {
        Window.Close();
        await _services.DisposeAsync();
    }

    /// <summary>Abre a janela e espera a primeira tela, ou a entrada com senha quando o aplicativo pede uma.</summary>
    protected async Task OpenAsync()
    {
        Window.Show();
        var start = Shell.StartAsync();
        await WaitForAsync(() => start.IsCompleted || Shell.Gate is not null, "abrir o aplicativo");
        if (start.IsCompleted)
        {
            await start;
        }

        await IdleAsync();
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }
}
