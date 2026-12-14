using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using LabelStudio.Desktop;
using LabelStudio.Desktop.Services;
using LabelStudio.Desktop.ViewModels;
using LabelStudio.Desktop.ViewModels.Dialogs;
using LabelStudio.Desktop.Views;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace LabelStudio.IntegrationTests.Support;

/// <summary>O aplicativo aberto, com a janela principal e todas as camadas. Use somente na linha da interface.</summary>
internal sealed class RunningApp
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(20);

    private readonly ServiceProvider _services;

    private RunningApp(ServiceProvider services, ShellViewModel shell, ShellWindow window, VirtualEquipment equipment, DataLocation location)
    {
        _services = services;
        Shell = shell;
        Window = window;
        Equipment = equipment;
        Location = location;
    }

    public ShellViewModel Shell { get; }

    public ShellWindow Window { get; }

    public VirtualEquipment Equipment { get; }

    public DataLocation Location { get; }

    public EditorViewModel Editor => Get<EditorViewModel>();

    public IReadOnlyList<string> Notifications => [.. Get<NotificationService>().Items.Select(item => item.Message)];

    public static async Task<RunningApp> StartAsync(string directory, Action<VirtualEquipment>? prepare = null)
    {
        var equipment = new VirtualEquipment();
        prepare?.Invoke(equipment);
        var location = new DataLocation(directory);
        var services = DesktopServices.Create(location, equipment.Install);
        services.GetRequiredService<ThemeService>().Apply(AppTheme.Light);
        var shell = services.GetRequiredService<ShellViewModel>();
        var window = new ShellWindow(shell)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            WindowState = WindowState.Normal,
            ShowInTaskbar = false,
            Width = 1360,
            Height = 860,
        };
        var app = new RunningApp(services, shell, window, equipment, location);
        window.Show();
        await shell.StartAsync();
        await app.IdleAsync();
        return app;
    }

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

    public async Task GoToAsync(AppPage page)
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

    /// <summary>Espera a conferência da etiqueta, que começa um instante depois da última alteração.</summary>
    public async Task CheckedAsync()
    {
        await Task.Delay(300);
        await IdleAsync();
    }

    public async Task CloseAsync()
    {
        // Como no encerramento normal: o rascunho é gravado antes de os serviços serem liberados.
        await Task.Run(Get<DraftKeeper>().SaveAsync);
        await CheckedAsync();
        Window.Close();
        await _services.DisposeAsync();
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

/// <summary>Produtos usados nos testes de interface.</summary>
internal static class SampleProducts
{
    public static Product Shirt => new() { Name = "Camiseta básica", Code = "CAM-001", Price = 59.90m, Size = "M", Color = "Azul", Barcode = "7891234567895" };

    public static Product Pants => new() { Name = "Calça jeans reta", Code = "CAL-010", Price = 189.90m, Size = "42", Color = "Preta", Barcode = "7891000315507" };

    public static Product Belt => new() { Name = "Cinto de couro", Code = "CIN-003", Price = 129m, Size = "95 cm", Color = "Marrom" };
}
