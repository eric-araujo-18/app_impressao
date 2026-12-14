using System.Collections.Specialized;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using LabelStudio.Desktop.ViewModels;

namespace LabelStudio.Desktop.Views;

/// <summary>Janela principal. Cuida apenas de foco, teclado e tamanho; todo o resto está em <see cref="ShellViewModel"/>.</summary>
public partial class ShellWindow : Window
{
    /// <summary>Abaixo desta largura a navegação mostra só os ícones.</summary>
    private const double CompactWidth = 1180;

    private const double NavigationWidth = 212;
    private const double CompactNavigationWidth = 60;

    public static readonly DependencyProperty IsCompactProperty = DependencyProperty.Register(
        nameof(IsCompact), typeof(bool), typeof(ShellWindow), new PropertyMetadata(false));

    private readonly ShellViewModel _viewModel;
    private readonly Stack<IInputElement?> _focusBeforeDialogs = [];

    public ShellWindow(ShellViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        _viewModel = viewModel;
        DataContext = viewModel;
        InitializeComponent();
        viewModel.Dialogs.Open.CollectionChanged += OnDialogsChanged;
        FitToScreen();
    }

    public bool IsCompact
    {
        get => (bool)GetValue(IsCompactProperty);
        set => SetValue(IsCompactProperty, value);
    }

    /// <summary>Traz a janela para a frente quando o usuário tenta abrir o programa outra vez.</summary>
    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        IsCompact = ActualWidth < CompactWidth;
        Navigation.Width = IsCompact ? CompactNavigationWidth : NavigationWidth;
        Brand.Visibility = IsCompact ? Visibility.Collapsed : Visibility.Visible;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (!e.Handled && _viewModel.HandleShortcut(key, Keyboard.Modifiers))
        {
            e.Handled = true;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _viewModel.Dialogs.Open.LastOrDefault() is not { } dialog)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            dialog.CancelCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && dialog.AcceptCommand is { } accept && accept.CanExecute(null))
        {
            accept.Execute(null);
            e.Handled = true;
        }
    }

    /// <summary>
    /// Quando o controle com o foco é desativado, o foco passa para a janela. Com um diálogo aberto ele volta para o diálogo, e
    /// não para os controles que estão atrás.
    /// </summary>
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        if (_viewModel.Dialogs.Open.Count > 0 && !DialogLayer.IsKeyboardFocusWithin)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => FocusDialog(_viewModel.Dialogs.Open.Count - 1));
        }
    }

    /// <summary>Em telas pequenas a janela começa maximizada em vez de ultrapassar a área visível.</summary>
    private void FitToScreen()
    {
        var area = SystemParameters.WorkArea;
        if (area.Width < Width || area.Height < Height)
        {
            Width = Math.Max(MinWidth, Math.Min(Width, area.Width));
            Height = Math.Max(MinHeight, Math.Min(Height, area.Height));
            WindowState = WindowState.Maximized;
        }
    }

    /// <summary>O foco entra no diálogo ao abrir e volta para onde estava ao fechar.</summary>
    private void OnDialogsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add)
        {
            _focusBeforeDialogs.Push(Keyboard.FocusedElement);
            var index = e.NewStartingIndex;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => FocusDialog(index));
        }
        else if (e.Action == NotifyCollectionChangedAction.Remove && _focusBeforeDialogs.TryPop(out var previous))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => RestoreFocus(previous));
        }
    }

    private void FocusDialog(int index)
    {
        // Campos com Ui.FocusOnLoad já pegaram o foco ao aparecer.
        if (DialogLayer.ItemContainerGenerator.ContainerFromIndex(index) is UIElement { IsKeyboardFocusWithin: false } container)
        {
            container.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
    }

    private void RestoreFocus(IInputElement? previous)
    {
        if (previous is UIElement { IsVisible: true } && Keyboard.Focus(previous) == previous)
        {
            return;
        }

        Focus();
    }
}
