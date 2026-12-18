using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace LabelStudio.Presentation.Services;

/// <summary>Tom de um aviso.</summary>
public enum NotificationKind
{
    Success,
    Info,
    Error,
}

/// <summary>Aviso breve, que some sozinho e pode oferecer uma ação, como "Desfazer".</summary>
public sealed partial class Notification(NotificationKind kind, string message, string? actionText, Action? action, Action<Notification> close)
    : ObservableObject
{
    public NotificationKind Kind => kind;

    public string Message => message;

    public string ActionText => actionText ?? string.Empty;

    public string Glyph => kind switch
    {
        NotificationKind.Success => "",
        NotificationKind.Error => "",
        _ => "",
    };

    /// <summary>Texto que os leitores de tela anunciam quando o aviso aparece.</summary>
    public override string ToString() => message;

    [RelayCommand]
    private void Close() => close(this);

    [RelayCommand]
    private void Act()
    {
        close(this);
        action?.Invoke();
    }
}

/// <summary>Avisos exibidos no canto da janela, sem interromper o trabalho.</summary>
public sealed class NotificationService
{
    private const int MaxVisible = 3;

    public ObservableCollection<Notification> Items { get; } = [];

    public void ShowSuccess(string message, string? actionText = null, Action? action = null) =>
        Show(NotificationKind.Success, message, TimeSpan.FromSeconds(action is null ? 5 : 8), actionText, action);

    public void ShowInfo(string message, string? actionText = null, Action? action = null) =>
        Show(NotificationKind.Info, message, TimeSpan.FromSeconds(8), actionText, action);

    /// <summary>Erros ficam mais tempo na tela, pois costumam exigir leitura.</summary>
    public void ShowError(string message, string? actionText = null, Action? action = null) =>
        Show(NotificationKind.Error, message, TimeSpan.FromSeconds(15), actionText, action);

    private void Show(NotificationKind kind, string message, TimeSpan duration, string? actionText, Action? action)
    {
        var item = new Notification(kind, message, actionText, action, closed => Items.Remove(closed));
        Items.Add(item);
        while (Items.Count > MaxVisible)
        {
            Items.RemoveAt(0);
        }

        var timer = new DispatcherTimer { Interval = duration };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Items.Remove(item);
        };
        timer.Start();
    }
}
