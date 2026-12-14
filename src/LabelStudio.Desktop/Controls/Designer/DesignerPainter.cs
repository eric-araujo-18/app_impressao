using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using SkiaSharp;

namespace LabelStudio.Desktop.Controls.Designer;

/// <summary>Desenha a área de trabalho: papel, conteúdo, limite da impressora e, durante a edição, seleção e guias.</summary>
internal static class DesignerPainter
{
    public static void Paint(SKCanvas canvas, DesignerFrame frame)
    {
        canvas.Clear(frame.Palette.Workspace);
        DrawPage(canvas, frame);
        DesignerOverlay.Draw(canvas, frame);
        RulerPainter.Draw(canvas, frame);
    }

    private static void DrawPage(SKCanvas canvas, DesignerFrame frame)
    {
        canvas.Save();
        canvas.Translate(frame.Origin);
        canvas.Scale(frame.Scale);
        ApplyRotation(canvas, frame.Layout);
        PaperPainter.DrawPaper(canvas, frame.Layout.Paper, frame.Palette, 1 / frame.Scale);
        if (frame.Result is not null)
        {
            PaperPainter.DrawDots(canvas, frame.Result, frame.Resolution.DotsPerMillimeter, frame.Scale * frame.PixelScale);
        }
        else
        {
            canvas.Save();
            canvas.Scale((float)(1 / frame.Resolution.DotsPerMillimeter));
            frame.Painter.Draw(canvas, frame.Page.Items);
            canvas.Restore();
        }

        DrawPrintableLimit(canvas, frame);
        canvas.Restore();
    }

    /// <summary>Leva o canvas do sentido de leitura para o sentido de saída do papel.</summary>
    private static void ApplyRotation(SKCanvas canvas, DesignerLayout layout)
    {
        var (width, height) = ((float)layout.PageSize.Width, (float)layout.PageSize.Height);
        switch (layout.Rotation)
        {
            case LabelOrientation.Rotated90:
                canvas.Translate(0, width);
                canvas.RotateDegrees(-90);
                break;
            case LabelOrientation.Rotated180:
                canvas.Translate(width, height);
                canvas.RotateDegrees(180);
                break;
            case LabelOrientation.Rotated270:
                canvas.Translate(height, 0);
                canvas.RotateDegrees(90);
                break;
        }
    }

    /// <summary>Marca a parte do papel que a cabeça de impressão não alcança.</summary>
    private static void DrawPrintableLimit(SKCanvas canvas, DesignerFrame frame)
    {
        var page = frame.Layout.PageSize;
        if (frame.PrintableWidthMm is not { } printable || page.Width <= printable + RectMm.Tolerance)
        {
            return;
        }

        var unit = 1 / frame.Scale;
        var area = new SKRect((float)printable, 0, (float)page.Width, (float)page.Height);
        using var fill = new SKPaint { Color = frame.Palette.Danger.WithAlpha(36) };
        using var line = new SKPaint { Color = frame.Palette.Danger.WithAlpha(150), StrokeWidth = unit, IsStroke = true, IsAntialias = true };
        canvas.DrawRect(area, fill);
        canvas.Save();
        canvas.ClipRect(area);
        for (var x = area.Left - area.Height; x < area.Right; x += 8 * unit)
        {
            canvas.DrawLine(x, area.Bottom, x + area.Height, area.Top, line);
        }

        canvas.Restore();
        line.StrokeWidth = 2 * unit;
        line.Color = frame.Palette.Danger;
        canvas.DrawLine(area.Left, -2, area.Left, area.Bottom + 2, line);
    }
}
