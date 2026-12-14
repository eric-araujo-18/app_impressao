using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.Controls.Designer;

/// <summary>
/// Área desenhada em milímetros, com zoom, rolagem e deslocamento pelo botão do meio ou pela barra de espaço. Deve ficar
/// dentro de um ScrollViewer com CanContentScroll, que fornece as barras de rolagem.
/// </summary>
public abstract class ZoomableCanvas : SkiaElement, IScrollInfo
{
    public const double MinZoom = 0.1;
    public const double MaxZoom = 12;

    private const double Padding = 20;
    private const double WheelStep = 48;
    private const double WheelZoom = 1.15;
    private const double ButtonZoom = 1.25;

    public static readonly DependencyProperty ZoomProperty = DependencyProperty.Register(
        nameof(Zoom),
        typeof(double),
        typeof(ZoomableCanvas),
        new FrameworkPropertyMetadata(
            1d,
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (d, e) => ((ZoomableCanvas)d).OnZoomChanged((double)e.OldValue)));

    public static readonly DependencyProperty IsFitToViewProperty = DependencyProperty.Register(
        nameof(IsFitToView),
        typeof(bool),
        typeof(ZoomableCanvas),
        new FrameworkPropertyMetadata(
            true,
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            (d, _) => ((ZoomableCanvas)d).UpdateMetrics()));

    private double _dipsPerMillimeter = 96 / 25.4;
    private Vector _scroll;
    private Size _extent;
    private Point? _zoomAnchor;
    private Point? _panStart;
    private Vector _panScroll;
    private bool _isUpdating;

    /// <summary>Botões de zoom fora do controle usam os comandos padrão do WPF, apontando para ele.</summary>
    static ZoomableCanvas()
    {
        Register(NavigationCommands.IncreaseZoom, canvas => canvas.ZoomAt(canvas.Center, ButtonZoom));
        Register(NavigationCommands.DecreaseZoom, canvas => canvas.ZoomAt(canvas.Center, 1 / ButtonZoom));
        Register(NavigationCommands.Zoom, canvas => canvas.SetCurrentValue(IsFitToViewProperty, true));
        return;

        static void Register(ICommand command, Action<ZoomableCanvas> execute) => CommandManager.RegisterClassCommandBinding(
            typeof(ZoomableCanvas),
            new CommandBinding(command, (sender, _) => execute((ZoomableCanvas)sender)));
    }

    protected ZoomableCanvas()
    {
        Focusable = true;
        FocusVisualStyle = null;
        Loaded += (_, _) => UpdateScale();
    }

    /// <summary>Escala em relação ao tamanho físico: 1 mostra em tamanho real.</summary>
    public double Zoom
    {
        get => (double)GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    /// <summary>Mantém o zoom ajustado para o conteúdo caber na área visível.</summary>
    public bool IsFitToView
    {
        get => (bool)GetValue(IsFitToViewProperty);
        set => SetValue(IsFitToViewProperty, value);
    }

    public ScrollViewer? ScrollOwner { get; set; }

    public bool CanHorizontallyScroll { get; set; }

    public bool CanVerticallyScroll { get; set; }

    public double ExtentWidth => _extent.Width;

    public double ExtentHeight => _extent.Height;

    public double ViewportWidth => ActualWidth;

    public double ViewportHeight => ActualHeight;

    public double HorizontalOffset => _scroll.X;

    public double VerticalOffset => _scroll.Y;

    /// <summary>Unidades do WPF por milímetro do conteúdo, no zoom atual.</summary>
    protected double UnitsPerMillimeter => Zoom * _dipsPerMillimeter;

    /// <summary>Onde fica o ponto zero do conteúdo, em unidades do WPF.</summary>
    protected Point Origin { get; private set; }

    /// <summary>Verdadeiro enquanto o usuário arrasta a área de trabalho.</summary>
    protected bool IsPanning => _panStart is not null;

    /// <summary>Centro da área visível, descontadas as réguas.</summary>
    private Point Center => new(
        Insets.Left + ((ActualWidth - Insets.Left) / 2),
        Insets.Top + ((ActualHeight - Insets.Top) / 2));

    /// <summary>Área, em milímetros, que deve ficar ao alcance da rolagem.</summary>
    protected abstract RectMm ContentArea { get; }

    /// <summary>Faixas ocupadas por réguas, que não fazem parte da área visível do conteúdo.</summary>
    protected virtual Thickness Insets => default;

    public void SetHorizontalOffset(double offset) => ScrollTo(new Vector(offset, _scroll.Y));

    public void SetVerticalOffset(double offset) => ScrollTo(new Vector(_scroll.X, offset));

    public void LineUp() => SetVerticalOffset(_scroll.Y - WheelStep);

    public void LineDown() => SetVerticalOffset(_scroll.Y + WheelStep);

    public void LineLeft() => SetHorizontalOffset(_scroll.X - WheelStep);

    public void LineRight() => SetHorizontalOffset(_scroll.X + WheelStep);

    public void PageUp() => SetVerticalOffset(_scroll.Y - ViewportHeight);

    public void PageDown() => SetVerticalOffset(_scroll.Y + ViewportHeight);

    public void PageLeft() => SetHorizontalOffset(_scroll.X - ViewportWidth);

    public void PageRight() => SetHorizontalOffset(_scroll.X + ViewportWidth);

    public void MouseWheelUp() => LineUp();

    public void MouseWheelDown() => LineDown();

    public void MouseWheelLeft() => LineLeft();

    public void MouseWheelRight() => LineRight();

    public Rect MakeVisible(Visual visual, Rect rectangle) => rectangle;

    /// <summary>Amplia ou reduz mantendo parado o ponto indicado.</summary>
    protected void ZoomAt(Point position, double factor)
    {
        _zoomAnchor = position;
        SetCurrentValue(IsFitToViewProperty, false);
        SetCurrentValue(ZoomProperty, Math.Clamp(Zoom * factor, MinZoom, MaxZoom));
        _zoomAnchor = null;
    }

    /// <summary>Converte um ponto da tela para milímetros do conteúdo.</summary>
    protected Point ToContent(Point position) =>
        new((position.X - Origin.X) / UnitsPerMillimeter, (position.Y - Origin.Y) / UnitsPerMillimeter);

    /// <summary>Recalcula zoom automático, posição e barras de rolagem, e redesenha.</summary>
    protected void UpdateMetrics()
    {
        if (_isUpdating || ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        _isUpdating = true;
        try
        {
            if (IsFitToView)
            {
                SetCurrentValue(ZoomProperty, GetFittingZoom());
            }

            UpdatePosition();
            ScrollOwner?.InvalidateScrollInfo();
            InvalidateVisual();
        }
        finally
        {
            _isUpdating = false;
        }
    }

    protected override Size MeasureOverride(Size availableSize) => new(
        double.IsInfinity(availableSize.Width) ? 400 : availableSize.Width,
        double.IsInfinity(availableSize.Height) ? 300 : availableSize.Height);

    protected override Size ArrangeOverride(Size finalSize) => finalSize;

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        UpdateMetrics();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        UpdateScale();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            ZoomAt(e.GetPosition(this), Math.Pow(WheelZoom, e.Delta / 120d));
            e.Handled = true;
        }
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            SetHorizontalOffset(_scroll.X - (e.Delta / 120d * WheelStep));
            e.Handled = true;
        }
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        var isPan = e.ChangedButton == MouseButton.Middle || (e.ChangedButton == MouseButton.Left && StartsPanning());
        if (isPan && CaptureMouse())
        {
            _panStart = e.GetPosition(this);
            _panScroll = _scroll;
            Cursor = Cursors.ScrollAll;
            e.Handled = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_panStart is { } start)
        {
            ScrollTo(_panScroll - (e.GetPosition(this) - start));
            e.Handled = true;
        }
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (_panStart is not null)
        {
            ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_panStart is not null)
        {
            _panStart = null;
            Cursor = null;
        }
    }

    /// <summary>Indica se o botão esquerdo deve arrastar a área em vez de agir sobre o conteúdo.</summary>
    protected virtual bool StartsPanning() => Keyboard.IsKeyDown(Key.Space);

    private void UpdateScale()
    {
        _dipsPerMillimeter = MonitorScale.GetDipsPerMillimeter(this);
        UpdateMetrics();
    }

    private void OnZoomChanged(double oldZoom)
    {
        if (_isUpdating || ActualWidth <= 0)
        {
            return;
        }

        // Mantém parado o ponto sob o ponteiro ou, nos botões de zoom, o centro da tela.
        var position = _zoomAnchor ?? Center;
        var oldUnits = oldZoom * _dipsPerMillimeter;
        var anchor = new Point((position.X - Origin.X) / oldUnits, (position.Y - Origin.Y) / oldUnits);
        UpdateMetrics();
        ScrollTo(_scroll + new Vector(
            Origin.X + (anchor.X * UnitsPerMillimeter) - position.X,
            Origin.Y + (anchor.Y * UnitsPerMillimeter) - position.Y));
    }

    private void ScrollTo(Vector offset)
    {
        _scroll = offset;
        UpdateMetrics();
    }

    private double GetFittingZoom()
    {
        var width = ActualWidth - Insets.Left - Insets.Right - (2 * Padding);
        var height = ActualHeight - Insets.Top - Insets.Bottom - (2 * Padding);
        var scale = Math.Min(width / ContentArea.Width, height / ContentArea.Height);
        return double.IsFinite(scale) ? Math.Clamp(scale / _dipsPerMillimeter, MinZoom, MaxZoom) : 1;
    }

    private void UpdatePosition()
    {
        var content = ContentArea;
        var (extentX, originX, scrollX) = Place(
            content.X, content.Width, ActualWidth, Insets.Left, Insets.Right, _scroll.X);
        var (extentY, originY, scrollY) = Place(
            content.Y, content.Height, ActualHeight, Insets.Top, Insets.Bottom, _scroll.Y);
        _extent = new Size(extentX, extentY);
        _scroll = new Vector(scrollX, scrollY);
        Origin = new Point(originX, originY);
    }

    /// <summary>Centraliza o que cabe e limita a rolagem do que não cabe, em um dos eixos.</summary>
    private (double Extent, double Origin, double Scroll) Place(
        double start, double length, double viewport, double insetStart, double insetEnd, double scroll)
    {
        var units = UnitsPerMillimeter;
        var size = (length * units) + (2 * Padding);
        var available = viewport - insetStart - insetEnd;
        if (size <= available + 0.5)
        {
            return (viewport, insetStart + ((available - (length * units)) / 2) - (start * units), 0);
        }

        var extent = size + insetStart + insetEnd;
        var limited = Math.Clamp(scroll, 0, extent - viewport);
        return (extent, insetStart + Padding - limited - (start * units), limited);
    }
}
