using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace LabelStudio.Desktop.Controls.Designer;

/// <summary>
/// Superfície desenhada com SkiaSharp, o mesmo motor que gera a impressão. A imagem tem exatamente os pontos do monitor,
/// portanto nada é redimensionado pelo WPF.
/// </summary>
public abstract class SkiaElement : FrameworkElement
{
    private WriteableBitmap? _bitmap;

    protected SkiaElement()
    {
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        ClipToBounds = true;
        UseLayoutRounding = true;
    }

    /// <summary>Desenha o conteúdo. A unidade do canvas é a do WPF (1/96 de polegada), já ajustada à escala do monitor.</summary>
    protected abstract void Paint(SKCanvas canvas, Size size);

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        var dpi = VisualTreeHelper.GetDpi(this);
        var width = (int)Math.Round(ActualWidth * dpi.DpiScaleX);
        var height = (int)Math.Round(ActualHeight * dpi.DpiScaleY);
        if (width <= 0 || height <= 0)
        {
            return;
        }

        if (_bitmap is null || _bitmap.PixelWidth != width || _bitmap.PixelHeight != height || Math.Abs(_bitmap.DpiX - dpi.PixelsPerInchX) > 0.5)
        {
            _bitmap = new WriteableBitmap(width, height, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32, palette: null);
        }

        _bitmap.Lock();
        try
        {
            var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var surface = SKSurface.Create(info, _bitmap.BackBuffer, _bitmap.BackBufferStride);
            surface.Canvas.Clear(SKColors.Transparent);
            surface.Canvas.Scale((float)dpi.DpiScaleX, (float)dpi.DpiScaleY);
            Paint(surface.Canvas, new Size(ActualWidth, ActualHeight));
            surface.Flush();
            _bitmap.AddDirtyRect(new Int32Rect(0, 0, width, height));
        }
        finally
        {
            _bitmap.Unlock();
        }

        drawingContext.DrawImage(_bitmap, new Rect(0, 0, width / dpi.DpiScaleX, height / dpi.DpiScaleY));
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        InvalidateVisual();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        InvalidateVisual();
    }
}
