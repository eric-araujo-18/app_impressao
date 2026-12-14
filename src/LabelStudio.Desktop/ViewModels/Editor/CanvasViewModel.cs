using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Editing;
using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Scenes;
using LabelStudio.Application.Services;
using LabelStudio.Desktop.Controls.Designer;
using LabelStudio.Desktop.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Rendering.Canvas;

namespace LabelStudio.Desktop.ViewModels.Editor;

/// <summary>Estado da área de desenho: cena calculada, zoom e composição exibida.</summary>
public sealed partial class CanvasViewModel : ObservableObject
{
    private const double ZoomStep = 1.25;

    private readonly ILabelLayoutEngine _layoutEngine;
    private readonly ILabelRasterizer _rasterizer;
    private readonly PrinterSelection _printers;
    private readonly ISettingsService _settings;
    private LabelDocument? _laidOutDocument;
    private int _lastActiveContent;

    public CanvasViewModel(
        LabelEditingSession session,
        ILabelLayoutEngine layoutEngine,
        ILabelRasterizer rasterizer,
        ScenePainter painter,
        PrinterSelection printers,
        ISettingsService settings)
    {
        Session = session;
        Painter = painter;
        _layoutEngine = layoutEngine;
        _rasterizer = rasterizer;
        _printers = printers;
        _settings = settings;
        session.Changed += (_, _) => OnSessionChanged();
        printers.Changed += (_, _) => Refresh(force: true);
        settings.Changed += (_, _) => OnSettingsChanged();
        Refresh(force: true);
    }

    /// <summary>A área de desenho precisa ser redesenhada.</summary>
    public event EventHandler? Invalidated;

    /// <summary>O usuário clicou em um elemento.</summary>
    public event EventHandler? ElementPicked;

    /// <summary>O usuário deu dois cliques em um elemento, para editar o conteúdo.</summary>
    public event EventHandler<LabelElement>? ElementActivated;

    public LabelEditingSession Session { get; }

    /// <summary>Desenho vetorial da cena, o mesmo usado na exportação para PDF.</summary>
    public ScenePainter Painter { get; }

    /// <summary>Composição posicionada na resolução da impressora em uso.</summary>
    public ScenePage Page { get; private set; } = null!;

    /// <summary>Problemas que deixam um elemento sem desenho, como um código de barras que não cabe.</summary>
    public IReadOnlyList<ValidationIssue> Omissions { get; private set; } = [];

    public PrintResolution Resolution { get; private set; }

    /// <summary>Pontos que serão impressos; calculados apenas no modo de resultado.</summary>
    public MonochromeBitmap? Raster { get; private set; }

    public double? PrintableWidthMm => _printers.PrintableWidthMm;

    public LengthUnit Unit => _settings.Current.Unit;

    public int CompositionCount => CompositionGeometry.CountCompositions(Session.Document);

    public bool HasManyCompositions => CompositionCount > 1;

    public string CompositionText => $"{CompositionIndex + 1} de {CompositionCount}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CompositionText))]
    [NotifyCanExecuteChangedFor(nameof(PreviousCompositionCommand), nameof(NextCompositionCommand))]
    public partial int CompositionIndex { get; private set; }

    /// <summary>Alterna entre editar e ver exatamente os pontos que a impressora recebe.</summary>
    [ObservableProperty]
    public partial bool IsResultVisible { get; set; }

    /// <summary>Escala em relação ao tamanho físico: 1 mostra a etiqueta em tamanho real.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZoomText))]
    public partial double Zoom { get; set; } = 1;

    /// <summary>Ajusta o zoom automaticamente para a composição caber na tela.</summary>
    [ObservableProperty]
    public partial bool IsFitToView { get; set; } = true;

    public string ZoomText => $"{Math.Round(Zoom * 100)}%";

    public bool ShowGrid
    {
        get => _settings.Current.ShowGrid;
        set => _ = _settings.UpdateAsync(settings => settings with { ShowGrid = value });
    }

    public bool SnapToGuides
    {
        get => _settings.Current.SnapToGuides;
        set => _ = _settings.UpdateAsync(settings => settings with { SnapToGuides = value });
    }

    public void NotifyPicked() => ElementPicked?.Invoke(this, EventArgs.Empty);

    public void NotifyActivated(LabelElement element) => ElementActivated?.Invoke(this, element);

    partial void OnIsResultVisibleChanged(bool value) => Refresh(force: true);

    partial void OnCompositionIndexChanged(int value) => Refresh(force: true);

    partial void OnZoomChanged(double value) => Invalidated?.Invoke(this, EventArgs.Empty);

    partial void OnIsFitToViewChanged(bool value) => Invalidated?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void ZoomIn() => SetZoom(Zoom * ZoomStep);

    [RelayCommand]
    private void ZoomOut() => SetZoom(Zoom / ZoomStep);

    [RelayCommand]
    private void ZoomToFit() => IsFitToView = true;

    [RelayCommand]
    private void ZoomToActualSize() => SetZoom(1);

    [RelayCommand(CanExecute = nameof(CanGoToPrevious))]
    private void PreviousComposition() => GoToComposition(CompositionIndex - 1);

    private bool CanGoToPrevious() => CompositionIndex > 0;

    [RelayCommand(CanExecute = nameof(CanGoToNext))]
    private void NextComposition() => GoToComposition(CompositionIndex + 1);

    private bool CanGoToNext() => CompositionIndex < CompositionCount - 1;

    /// <summary>Define o zoom escolhido pelo usuário, o que desliga o ajuste automático.</summary>
    public void SetZoom(double zoom)
    {
        IsFitToView = false;
        Zoom = Math.Clamp(zoom, ZoomableCanvas.MinZoom, ZoomableCanvas.MaxZoom);
    }

    private void GoToComposition(int index)
    {
        CompositionIndex = Math.Clamp(index, 0, CompositionCount - 1);
        if (Session.Document.Composition.ContentMode == ContentMode.Individual)
        {
            _lastActiveContent = CompositionIndex * Session.Document.Composition.Count;
            Session.ActivateContent(_lastActiveContent);
        }
    }

    private void OnSessionChanged()
    {
        // Ao escolher outra etiqueta na lista, o desenho acompanha a composição em que ela está.
        if (Session.ActiveContentIndex != _lastActiveContent)
        {
            _lastActiveContent = Session.ActiveContentIndex;
            CompositionIndex = Math.Min(Session.ActiveContentIndex / Session.Document.Composition.Count, CompositionCount - 1);
        }

        if (CompositionIndex >= CompositionCount)
        {
            CompositionIndex = CompositionCount - 1;
        }

        Refresh(force: false);
    }

    private void OnSettingsChanged()
    {
        OnPropertyChanged(nameof(ShowGrid));
        OnPropertyChanged(nameof(SnapToGuides));
        Invalidated?.Invoke(this, EventArgs.Empty);
    }

    private void Refresh(bool force)
    {
        if (force || !ReferenceEquals(_laidOutDocument, Session.Document))
        {
            _laidOutDocument = Session.Document;
            Resolution = _printers.Resolution;
            var scene = _layoutEngine.LayoutComposition(Session.Document, Resolution, CompositionIndex, includePlaceholders: !IsResultVisible);
            Page = scene.Pages[0];
            Omissions = [.. scene.Issues.Where(issue => issue is { Severity: IssueSeverity.Error, ElementId: not null })];
            Raster = IsResultVisible ? _rasterizer.Rasterize(Page) : null;
            OnPropertyChanged(nameof(CompositionCount));
            OnPropertyChanged(nameof(CompositionText));
            OnPropertyChanged(nameof(HasManyCompositions));
            PreviousCompositionCommand.NotifyCanExecuteChanged();
            NextCompositionCommand.NotifyCanExecuteChanged();
        }

        Invalidated?.Invoke(this, EventArgs.Empty);
    }
}
