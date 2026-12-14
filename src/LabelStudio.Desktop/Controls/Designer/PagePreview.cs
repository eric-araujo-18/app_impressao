using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.ValueObjects;
using SkiaSharp;

namespace LabelStudio.Desktop.Controls.Designer;

/// <summary>Mostra os pontos exatos de um formulário sobre o papel. O botão esquerdo arrasta a área visível.</summary>
public sealed class PagePreview : ZoomableCanvas
{
    public static readonly DependencyProperty PageProperty = DependencyProperty.Register(
        nameof(Page), typeof(ScenePage), typeof(PagePreview), new PropertyMetadata(null, (d, _) => ((PagePreview)d).Refresh()));

    public static readonly DependencyProperty RasterProperty = DependencyProperty.Register(
        nameof(Raster), typeof(MonochromeBitmap), typeof(PagePreview), new PropertyMetadata(null, (d, _) => ((PagePreview)d).OnRasterChanged()));

    public static readonly DependencyProperty ResolutionProperty = DependencyProperty.Register(
        nameof(Resolution), typeof(PrintResolution), typeof(PagePreview), new PropertyMetadata(PrintResolution.Dpi203, (d, _) => ((PagePreview)d).Refresh()));

    public static readonly DependencyProperty CompositionProperty = DependencyProperty.Register(
        nameof(Composition), typeof(CompositionSettings), typeof(PagePreview), new PropertyMetadata(null, (d, _) => ((PagePreview)d).Refresh()));

    private static readonly DependencyProperty ThemeMarkerProperty = DependencyProperty.Register(
        "ThemeMarker", typeof(Brush), typeof(PagePreview), new PropertyMetadata(null, (d, _) => ((PagePreview)d).OnThemeChanged()));

    private PaperShape? _paper;
    private SKImage? _image;
    private DesignerPalette? _palette;

    public PagePreview()
    {
        SetResourceReference(ThemeMarkerProperty, "Brush.Workspace");
    }

    public ScenePage? Page
    {
        get => (ScenePage?)GetValue(PageProperty);
        set => SetValue(PageProperty, value);
    }

    public MonochromeBitmap? Raster
    {
        get => (MonochromeBitmap?)GetValue(RasterProperty);
        set => SetValue(RasterProperty, value);
    }

    public PrintResolution Resolution
    {
        get => (PrintResolution)GetValue(ResolutionProperty);
        set => SetValue(ResolutionProperty, value);
    }

    /// <summary>Disposição das etiquetas, para desenhar o papel inteiro quando elas ficam no mesmo adesivo.</summary>
    public CompositionSettings? Composition
    {
        get => (CompositionSettings?)GetValue(CompositionProperty);
        set => SetValue(CompositionProperty, value);
    }

    protected override RectMm ContentArea => _paper?.Liner ?? new RectMm(0, 0, 50, 30);

    protected override bool StartsPanning() => true;

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    protected override void Paint(SKCanvas canvas, Size size)
    {
        _palette ??= DesignerPalette.FromTheme(this);
        canvas.Clear(_palette.Workspace);
        if (_paper is null)
        {
            return;
        }

        var scale = (float)UnitsPerMillimeter;
        canvas.Translate((float)Origin.X, (float)Origin.Y);
        var middle = (float)_paper.Size.Width / 2 * scale;
        DesignerText.DrawFeedDirection(canvas, new SKPoint(middle, -(float)PaperShape.FeedMarginMm * scale), new SKPoint(middle, 0), _palette.Note);
        canvas.Scale(scale);
        PaperPainter.DrawPaper(canvas, _paper, _palette, 1 / scale);
        if (_image is not null)
        {
            PaperPainter.DrawDots(canvas, _image, Resolution.DotsPerMillimeter, scale * VisualTreeHelper.GetDpi(this).DpiScaleX);
        }
    }

    private void OnRasterChanged()
    {
        _image?.Dispose();
        _image = Raster is null ? null : PaperPainter.CreateImage(Raster);
        InvalidateVisual();
    }

    private void OnThemeChanged()
    {
        _palette = null;
        InvalidateVisual();
    }

    private void Refresh()
    {
        _paper = Page is { } page
            ? new PaperShape(
                page.Size,
                [.. page.Labels.Select(label => (ToMillimeters(label.Bounds), label.ContentIndex is null))],
                Composition is not null && page.Labels.Count > 1 && DesignerLayout.IsSinglePaper(Composition))
            : null;
        UpdateMetrics();
    }

    private RectMm ToMillimeters(DotRect area) => new(
        Resolution.ToMillimeters(area.X),
        Resolution.ToMillimeters(area.Y),
        Resolution.ToMillimeters(area.Width),
        Resolution.ToMillimeters(area.Height));
}
