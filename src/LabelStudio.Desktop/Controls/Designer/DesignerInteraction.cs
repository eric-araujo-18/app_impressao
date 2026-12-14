using LabelStudio.Application.Editing;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.Controls.Designer;

/// <summary>Forma do ponteiro sobre a área de desenho.</summary>
public enum DesignerCursor
{
    Default,
    Move,
    ResizeHorizontal,
    ResizeVertical,
    ResizeDiagonalDown,
    ResizeDiagonalUp,
}

/// <summary>
/// Comportamento do ponteiro na área de desenho: selecionar, arrastar, redimensionar e laçar elementos. Recebe posições em
/// milímetros e não depende do WPF, portanto pode ser testado diretamente.
/// </summary>
public sealed class DesignerInteraction(LabelEditingSession session)
{
    private const double SnapReach = 6;
    private const double DragThreshold = 3;

    /// <summary>Passo das posições obtidas com o mouse, quando não há encaixe.</summary>
    private const double StepMm = 0.1;

    private enum Mode
    {
        None,
        Move,
        Resize,
        Marquee,
    }

    private Mode _mode;
    private bool _hasMoved;
    private double _startX;
    private double _startY;
    private ResizeHandle _handle;
    private IReadOnlyList<LabelElement> _originals = [];
    private SnapLines _snapLines = new([], []);
    private Guid? _selectOnRelease;
    private bool _addsToSelection;
    private int _repeatedSlot;
    private double _unitsPerMillimeter = 1;
    private DesignerHitTest _hitTest = new(session, null, 1);

    /// <summary>O usuário escolheu um elemento com o ponteiro.</summary>
    public event EventHandler? ElementPicked;

    /// <summary>O usuário deu dois cliques em um elemento.</summary>
    public event EventHandler<LabelElement>? ElementActivated;

    public DesignerLayout? Layout { get; private set; }

    /// <summary>Aproxima o elemento arrastado de margens, centro e demais elementos.</summary>
    public bool IsSnapEnabled { get; set; } = true;

    /// <summary>Elemento sob o ponteiro e a etiqueta em que ele está.</summary>
    public (Guid ElementId, DesignerLabel Label)? Hovered { get; private set; }

    /// <summary>Guia vertical em vigor, em milímetros dentro da etiqueta.</summary>
    public double? GuideX { get; private set; }

    /// <summary>Guia horizontal em vigor, em milímetros dentro da etiqueta.</summary>
    public double? GuideY { get; private set; }

    /// <summary>Área do laço de seleção, em milímetros na tela.</summary>
    public RectMm? Marquee { get; private set; }

    /// <summary>Verdadeiro enquanto um elemento está sendo movido ou redimensionado.</summary>
    public bool IsChanging => _hasMoved && _mode is Mode.Move or Mode.Resize;

    /// <summary>Verdadeiro enquanto a caixa está sendo redimensionada.</summary>
    public bool IsResizing => _hasMoved && _mode == Mode.Resize;

    /// <summary>Etiqueta que recebe a seleção e as alças.</summary>
    public DesignerLabel? ActiveLabel
    {
        get
        {
            var labels = Layout?.Labels ?? [];
            return session.Document.Composition.ContentMode == ContentMode.Repeat
                ? labels.FirstOrDefault(label => label.Slot == _repeatedSlot) ?? (labels.Count > 0 ? labels[0] : null)
                : labels.FirstOrDefault(label => label.ContentIndex == session.ActiveContentIndex);
        }
    }

    /// <summary>Alças do elemento selecionado; vazio quando há nenhum ou vários.</summary>
    public IReadOnlyList<DesignerHandle> Handles =>
        ActiveLabel is { } label && session.SelectedElements is [var element] ? _hitTest.GetHandles(element, label) : [];

    /// <summary>Informa a geometria atual da tela.</summary>
    /// <param name="layout">Composição exibida.</param>
    /// <param name="unitsPerMillimeter">Unidades da tela por milímetro, para as tolerâncias do ponteiro.</param>
    public void Update(DesignerLayout layout, double unitsPerMillimeter)
    {
        Layout = layout;
        _unitsPerMillimeter = unitsPerMillimeter;
        _hitTest = new DesignerHitTest(session, layout, unitsPerMillimeter);
    }

    public DesignerCursor GetCursor(double x, double y)
    {
        if ((_mode == Mode.None ? FindHandle(x, y) : _mode == Mode.Resize ? _handle : null) is { } handle)
        {
            return GetCursor(handle);
        }

        return _mode == Mode.Move || (_mode == Mode.None && _hitTest.FindElement(x, y) is not null) ? DesignerCursor.Move : DesignerCursor.Default;
    }

    /// <summary>Acompanha o ponteiro sem botão pressionado.</summary>
    /// <returns>Verdadeiro quando o destaque mudou e a tela deve ser redesenhada.</returns>
    public bool Hover(double x, double y)
    {
        (Guid, DesignerLabel)? hovered = _hitTest.FindElement(x, y) is { } hit ? (hit.Element.Id, hit.Label) : null;
        if (hovered == Hovered)
        {
            return false;
        }

        Hovered = hovered;
        return true;
    }

    public void Leave() => Hovered = null;

    /// <summary>Botão pressionado: seleciona e prepara o arraste.</summary>
    /// <param name="x">Posição horizontal, em milímetros.</param>
    /// <param name="y">Posição vertical, em milímetros.</param>
    /// <param name="toggles">Shift ou Ctrl: acrescenta ou retira da seleção.</param>
    public void Press(double x, double y, bool toggles)
    {
        (_startX, _startY) = (x, y);
        _hasMoved = false;
        _selectOnRelease = null;
        _addsToSelection = toggles;
        if (!toggles && FindHandle(x, y) is { } handle)
        {
            _handle = handle;
            Begin(Mode.Resize);
            return;
        }

        if (_hitTest.FindElement(x, y) is not { } hit)
        {
            ActivateLabelAt(x, y);
            if (!toggles)
            {
                session.Select();
            }

            _mode = Mode.Marquee;
            return;
        }

        Activate(hit.Label);
        var id = hit.Element.Id;
        if (toggles)
        {
            session.ToggleSelection(id);
        }
        else if (!session.SelectedIds.Contains(id))
        {
            session.Select(id);
        }
        else if (session.SelectedIds.Count > 1)
        {
            // Pode ser o início do arraste do grupo; só um clique simples reduz a seleção a este elemento.
            _selectOnRelease = id;
        }

        ElementPicked?.Invoke(this, EventArgs.Empty);
        Begin(session.SelectedIds.Contains(id) ? Mode.Move : Mode.None);
    }

    /// <summary>Dois cliques: pede a edição do conteúdo do elemento.</summary>
    public void Activate(double x, double y)
    {
        if (_hitTest.FindElement(x, y) is { } hit)
        {
            ElementActivated?.Invoke(this, hit.Element);
        }
    }

    /// <summary>Seleciona o elemento sob o ponteiro para o menu de contexto, sem desfazer uma seleção múltipla que o inclua.</summary>
    public void PickForMenu(double x, double y)
    {
        if (_hitTest.FindElement(x, y) is not { } hit)
        {
            session.Select();
            return;
        }

        Activate(hit.Label);
        if (!session.SelectedIds.Contains(hit.Element.Id))
        {
            session.Select(hit.Element.Id);
        }

        ElementPicked?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Ponteiro movido com o botão pressionado.</summary>
    public void Drag(double x, double y, bool ignoresGuides)
    {
        if (_mode == Mode.None)
        {
            return;
        }

        var (deltaX, deltaY) = (x - _startX, y - _startY);
        if (!_hasMoved)
        {
            if (Math.Max(Math.Abs(deltaX), Math.Abs(deltaY)) * _unitsPerMillimeter < DragThreshold)
            {
                return;
            }

            _hasMoved = true;
            if (_mode is Mode.Move or Mode.Resize)
            {
                session.BeginGesture();
            }
        }

        var threshold = IsSnapEnabled && !ignoresGuides ? SnapReach / _unitsPerMillimeter : 0;
        switch (_mode)
        {
            case Mode.Move:
                Move(deltaX, deltaY, threshold);
                break;
            case Mode.Resize:
                Resize(deltaX, deltaY, threshold);
                break;
            case Mode.Marquee:
                Marquee = new RectMm(Math.Min(x, _startX), Math.Min(y, _startY), Math.Abs(deltaX), Math.Abs(deltaY));
                break;
        }
    }

    /// <summary>Botão solto: conclui o arraste ou o clique.</summary>
    public void Release()
    {
        if (IsChanging)
        {
            session.EndGesture();
        }
        else if (_mode == Mode.Marquee && Marquee is { } area)
        {
            SelectInside(area);
        }
        else if (_selectOnRelease is { } id)
        {
            session.Select(id);
        }

        Reset();
    }

    /// <summary>Desiste do arraste em andamento e volta tudo ao lugar.</summary>
    /// <returns>Falso quando não havia nada em andamento.</returns>
    public bool Cancel()
    {
        if (_mode == Mode.None)
        {
            return false;
        }

        if (IsChanging)
        {
            session.CancelGesture();
        }

        Reset();
        return true;
    }

    /// <summary>Caixa do elemento na tela, em milímetros.</summary>
    internal static RectMm ToView(RectMm bounds, DesignerLabel label) =>
        bounds with { X = bounds.X + label.Bounds.X, Y = bounds.Y + label.Bounds.Y };

    private static DesignerCursor GetCursor(ResizeHandle handle) => handle switch
    {
        ResizeHandle.Left or ResizeHandle.Right => DesignerCursor.ResizeHorizontal,
        ResizeHandle.Top or ResizeHandle.Bottom => DesignerCursor.ResizeVertical,
        ResizeHandle.TopLeft or ResizeHandle.BottomRight => DesignerCursor.ResizeDiagonalDown,
        _ => DesignerCursor.ResizeDiagonalUp,
    };

    private static double Snap(double value) => Math.Round(value / StepMm) * StepMm;

    private void Begin(Mode mode)
    {
        _mode = mode;
        _originals = session.SelectedElements;
        var selected = session.SelectedIds;
        _snapLines = SnapCalculator.GetLines(
            session.Document.DesignSize,
            session.Document.Margins,
            session.Document.Elements.Where(element => element.IsVisible && !selected.Contains(element.Id)).Select(element => element.Bounds));
    }

    private void Reset()
    {
        _mode = Mode.None;
        _hasMoved = false;
        _selectOnRelease = null;
        _originals = [];
        Marquee = null;
        GuideX = null;
        GuideY = null;
    }

    private void Move(double deltaX, double deltaY, double threshold)
    {
        if (_originals.Count == 0)
        {
            return;
        }

        var size = session.Document.DesignSize;
        var start = ElementArranger.GetBounds([.. _originals.Select(element => element.Bounds)]);
        var box = (start with { X = Snap(start.X + deltaX), Y = Snap(start.Y + deltaY) }).FitInside(RectMm.FromSize(size));
        var (shiftX, guideX) = SnapCalculator.FindShift([box.X, box.CenterX, box.Right], _snapLines.X, threshold);
        var (shiftY, guideY) = SnapCalculator.FindShift([box.Y, box.CenterY, box.Bottom], _snapLines.Y, threshold);
        GuideX = guideX;
        GuideY = guideY;

        var (moveX, moveY) = (box.X + shiftX - start.X, box.Y + shiftY - start.Y);
        session.UpdateSelection(element =>
        {
            var original = _originals.First(candidate => candidate.Id == element.Id);
            element.XMm = Math.Round(original.XMm + moveX, 2);
            element.YMm = Math.Round(original.YMm + moveY, 2);
        });
    }

    private void Resize(double deltaX, double deltaY, double threshold)
    {
        if (_originals is not [var original])
        {
            return;
        }

        var size = session.Document.DesignSize;
        if (original.Kind.IsText() && ElementResizer.IsCorner(_handle))
        {
            var scaled = ElementResizer.ResizeProportionally(original.Bounds, _handle, deltaX, deltaY, size, original.MinimumSideMm);
            session.UpdateSelection(element =>
            {
                SetBounds(element, scaled.Bounds);
                element.FontSizePt = LayoutScaler.ScaleFont(original.FontSizePt, scaled.Scale);
            });
            return;
        }

        var bounds = original.Bounds;
        var edgeX = ElementResizer.MovesLeft(_handle) ? bounds.X : bounds.Right;
        var edgeY = ElementResizer.MovesTop(_handle) ? bounds.Y : bounds.Bottom;
        var (targetX, targetY) = (Snap(edgeX + deltaX), Snap(edgeY + deltaY));
        GuideX = null;
        GuideY = null;
        if (ElementResizer.MovesLeft(_handle) || ElementResizer.MovesRight(_handle))
        {
            (var shift, GuideX) = SnapCalculator.FindShift([targetX], _snapLines.X, threshold);
            targetX += shift;
        }

        if (ElementResizer.MovesTop(_handle) || ElementResizer.MovesBottom(_handle))
        {
            (var shift, GuideY) = SnapCalculator.FindShift([targetY], _snapLines.Y, threshold);
            targetY += shift;
        }

        var result = ElementResizer.ResizeFreely(bounds, _handle, targetX - edgeX, targetY - edgeY, size, original.MinimumSideMm);
        session.UpdateSelection(element => SetBounds(element, result.Bounds));
    }

    private static void SetBounds(LabelElement element, RectMm bounds)
    {
        element.XMm = Math.Round(bounds.X, 2);
        element.YMm = Math.Round(bounds.Y, 2);
        element.WidthMm = Math.Round(bounds.Width, 3);
        element.HeightMm = Math.Round(bounds.Height, 3);
    }

    private void SelectInside(RectMm area)
    {
        if (ActiveLabel is not { } label)
        {
            return;
        }

        // Molduras envolvem outros elementos: só entram no laço quando estão inteiras dentro dele.
        var found = session.Document.Elements
            .Where(element => element.IsVisible)
            .Where(element => element.Kind == ElementKind.Frame
                ? area.Contains(ToView(element.Bounds, label))
                : area.Intersects(ToView(element.Bounds, label)))
            .Select(element => element.Id)
            .ToList();
        session.Select(_addsToSelection ? session.SelectedIds.Concat(found) : found);
        if (session.SelectedIds.Count > 0)
        {
            ElementPicked?.Invoke(this, EventArgs.Empty);
        }
    }

    private ResizeHandle? FindHandle(double x, double y) => _hitTest.FindHandle(ActiveLabel, x, y);

    private void ActivateLabelAt(double x, double y)
    {
        if (_hitTest.FindLabel(x, y) is { } label)
        {
            Activate(label);
        }
    }

    private void Activate(DesignerLabel label)
    {
        if (session.Document.Composition.ContentMode == ContentMode.Repeat)
        {
            _repeatedSlot = label.Slot;
        }
        else if (label.ContentIndex is { } index && index != session.ActiveContentIndex)
        {
            session.ActivateContent(index);
        }
    }
}
