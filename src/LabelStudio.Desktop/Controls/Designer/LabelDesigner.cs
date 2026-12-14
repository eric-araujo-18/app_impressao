using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LabelStudio.Application.Scenes;
using LabelStudio.Desktop.ViewModels.Editor;
using LabelStudio.Domain.ValueObjects;
using SkiaSharp;

namespace LabelStudio.Desktop.Controls.Designer;

/// <summary>
/// Área de desenho da etiqueta: mostra a composição no papel, em tempo real, e permite mover, redimensionar e selecionar os
/// elementos com o mouse ou o teclado.
/// </summary>
public sealed class LabelDesigner : ZoomableCanvas
{
    private const double SmallStepMm = 0.1;
    private const double NormalStepMm = 0.5;
    private const double LargeStepMm = 5;

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(CanvasViewModel),
        typeof(LabelDesigner),
        new PropertyMetadata(null, (d, e) => ((LabelDesigner)d).OnViewModelChanged((CanvasViewModel?)e.OldValue, (CanvasViewModel?)e.NewValue)));

    /// <summary>Faixa livre embaixo do desenho, para controles colocados sobre ele.</summary>
    public static readonly DependencyProperty BottomReserveProperty = DependencyProperty.Register(
        nameof(BottomReserve), typeof(double), typeof(LabelDesigner), new PropertyMetadata(0d, (d, _) => ((LabelDesigner)d).UpdateMetrics()));

    /// <summary>Acompanha um pincel do tema apenas para saber quando as cores mudam.</summary>
    private static readonly DependencyProperty ThemeMarkerProperty = DependencyProperty.Register(
        "ThemeMarker", typeof(Brush), typeof(LabelDesigner), new PropertyMetadata(null, (d, _) => ((LabelDesigner)d).OnThemeChanged()));

    private DesignerInteraction? _interaction;
    private DesignerLayout? _layout;
    private DesignerPalette? _palette;
    private MonochromeBitmap? _raster;
    private SKImage? _result;

    public LabelDesigner()
    {
        SetResourceReference(ThemeMarkerProperty, "Brush.Workspace");
    }

    public CanvasViewModel? ViewModel
    {
        get => (CanvasViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public double BottomReserve
    {
        get => (double)GetValue(BottomReserveProperty);
        set => SetValue(BottomReserveProperty, value);
    }

    protected override Thickness Insets => new(RulerPainter.Thickness, RulerPainter.Thickness, 0, BottomReserve);

    protected override RectMm ContentArea => _layout is null ? new RectMm(0, 0, 50, 30) : _layout.ToView(_layout.Paper.Liner);

    private bool CanEdit => ViewModel is { IsResultVisible: false } && _interaction is not null;

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    protected override void Paint(SKCanvas canvas, Size size)
    {
        if (ViewModel is not { } viewModel || _interaction is null || _layout is null)
        {
            return;
        }

        _interaction.Update(_layout, UnitsPerMillimeter);
        _palette ??= DesignerPalette.FromTheme(this);
        DesignerPainter.Paint(canvas, new DesignerFrame
        {
            Session = viewModel.Session,
            Interaction = _interaction,
            Layout = _layout,
            Page = viewModel.Page,
            Omissions = viewModel.Omissions,
            Resolution = viewModel.Resolution,
            Painter = viewModel.Painter,
            Palette = _palette,
            Result = _result,
            Scale = (float)UnitsPerMillimeter,
            PixelScale = (float)VisualTreeHelper.GetDpi(this).DpiScaleX,
            Origin = new SKPoint((float)Origin.X, (float)Origin.Y),
            Viewport = new SKSize((float)size.Width, (float)size.Height),
            PrintableWidthMm = viewModel.PrintableWidthMm,
            Unit = viewModel.Unit,
            ShowGrid = viewModel.ShowGrid,
        });
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        base.OnMouseDown(e);
        if (e.Handled || !CanEdit || _layout is null)
        {
            return;
        }

        var position = ToContent(e.GetPosition(this));
        _interaction!.Update(_layout, UnitsPerMillimeter);
        if (e.ChangedButton == MouseButton.Right)
        {
            _interaction.PickForMenu(position.X, position.Y);
        }
        else if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2)
        {
            _interaction.Activate(position.X, position.Y);
            e.Handled = true;
        }
        else if (e.ChangedButton == MouseButton.Left)
        {
            _interaction.Press(position.X, position.Y, toggles: (Keyboard.Modifiers & (ModifierKeys.Shift | ModifierKeys.Control)) != 0);
            CaptureMouse();
            e.Handled = true;
        }

        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.Handled || IsPanning)
        {
            return;
        }

        if (!CanEdit)
        {
            Cursor = null;
            return;
        }

        var position = ToContent(e.GetPosition(this));
        if (IsMouseCaptured)
        {
            _interaction!.Drag(position.X, position.Y, ignoresGuides: Keyboard.Modifiers.HasFlag(ModifierKeys.Alt));
            InvalidateVisual();
        }
        else if (_interaction!.Hover(position.X, position.Y))
        {
            InvalidateVisual();
        }

        Cursor = StartsPanning() ? Cursors.Hand : ToCursor(_interaction.GetCursor(position.X, position.Y));
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (!e.Handled && e.ChangedButton == MouseButton.Left && IsMouseCaptured)
        {
            _interaction?.Release();
            ReleaseMouseCapture();
            InvalidateVisual();
            e.Handled = true;
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);

        // Outra janela tomou o ponteiro no meio do arraste: nada é alterado.
        if (_interaction?.Cancel() == true)
        {
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _interaction?.Leave();
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && CanEdit)
        {
            // Alt durante o arraste desliga o encaixe; sem isto, o Windows abriria o menu da janela ao soltar a tecla.
            var isAltWhileDragging = IsMouseCaptured && e.Key == Key.System;
            e.Handled = isAltWhileDragging || HandleKey(e.Key, Keyboard.Modifiers);
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space)
        {
            Cursor = null;
        }
        else if (IsMouseCaptured && e.Key == Key.System)
        {
            e.Handled = true;
        }
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        InvalidateVisual();
    }

    /// <summary>O menu só faz sentido com algo selecionado e em edição.</summary>
    protected override void OnContextMenuOpening(ContextMenuEventArgs e)
    {
        base.OnContextMenuOpening(e);
        e.Handled = !CanEdit || ViewModel!.Session.SelectedIds.Count == 0;
    }

    private static Cursor ToCursor(DesignerCursor cursor) => cursor switch
    {
        DesignerCursor.Move => Cursors.SizeAll,
        DesignerCursor.ResizeHorizontal => Cursors.SizeWE,
        DesignerCursor.ResizeVertical => Cursors.SizeNS,
        DesignerCursor.ResizeDiagonalDown => Cursors.SizeNWSE,
        DesignerCursor.ResizeDiagonalUp => Cursors.SizeNESW,
        _ => Cursors.Arrow,
    };

    private bool HandleKey(Key key, ModifierKeys modifiers)
    {
        var session = ViewModel!.Session;
        switch (key)
        {
            case Key.Space:
                Cursor = Cursors.Hand;
                return true;
            case Key.Escape when _interaction!.Cancel():
                ReleaseMouseCapture();
                InvalidateVisual();
                return true;
            case Key.Escape when session.SelectedIds.Count > 0:
                session.Select();
                return true;
            case Key.Delete or Key.Back when session.SelectedIds.Count > 0:
                session.DeleteSelection();
                return true;
            case Key.A when modifiers == ModifierKeys.Control:
                session.SelectAll();
                return true;
            case Key.Enter or Key.F2 when session.SelectedElements is [var element]:
                ViewModel.NotifyActivated(element);
                return true;
            case Key.Tab:
                return SelectNext(modifiers == ModifierKeys.Shift ? -1 : 1);
            case Key.Left or Key.Right or Key.Up or Key.Down when session.SelectedIds.Count > 0:
                var step = modifiers switch
                {
                    ModifierKeys.Shift => LargeStepMm,
                    ModifierKeys.Control => SmallStepMm,
                    _ => NormalStepMm,
                };
                var horizontal = key == Key.Left ? -step : key == Key.Right ? step : 0;
                var vertical = key == Key.Up ? -step : key == Key.Down ? step : 0;
                session.MoveSelection(horizontal, vertical, mergeKey: "nudge");
                return true;
            default:
                return false;
        }
    }

    /// <summary>Percorre os elementos com Tab. Depois do último, o foco segue para o próximo controle da tela.</summary>
    private bool SelectNext(int step)
    {
        var session = ViewModel!.Session;
        var visible = session.Document.Elements.Where(element => element.IsVisible).Select(element => element.Id).ToList();
        var edge = step > 0 ? visible.LastOrDefault() : visible.FirstOrDefault();
        if (visible.Count == 0 || (session.SelectedIds.Count > 0 && session.SelectedIds[^1] == edge))
        {
            return false;
        }

        session.SelectNext(step);
        return true;
    }

    private void OnViewModelChanged(CanvasViewModel? oldValue, CanvasViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.Invalidated -= OnInvalidated;
        }

        _interaction = null;
        if (newValue is null)
        {
            return;
        }

        newValue.Invalidated += OnInvalidated;
        _interaction = new DesignerInteraction(newValue.Session);
        _interaction.ElementPicked += (_, _) => newValue.NotifyPicked();
        _interaction.ElementActivated += (_, element) => newValue.NotifyActivated(element);
        Refresh();
    }

    private void OnInvalidated(object? sender, EventArgs e) => Refresh();

    private void OnThemeChanged()
    {
        _palette = null;
        InvalidateVisual();
    }

    private void Refresh()
    {
        if (ViewModel is not { } viewModel || _interaction is null)
        {
            return;
        }

        _layout = DesignerLayout.Create(viewModel.Session.Document, viewModel.Page.CompositionIndex, isUpright: !viewModel.IsResultVisible);
        _interaction.IsSnapEnabled = viewModel.SnapToGuides;
        if (!ReferenceEquals(_raster, viewModel.Raster))
        {
            _raster = viewModel.Raster;
            _result?.Dispose();
            _result = _raster is null ? null : PaperPainter.CreateImage(_raster);
        }

        UpdateMetrics();
    }
}
