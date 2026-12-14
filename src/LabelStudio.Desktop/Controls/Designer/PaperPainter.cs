using LabelStudio.Application.Scenes;
using LabelStudio.Domain.ValueObjects;
using SkiaSharp;

namespace LabelStudio.Desktop.Controls.Designer;

/// <summary>Papel em que a composição é impressa, em milímetros e no sentido de saída da impressora.</summary>
/// <param name="Size">Tamanho da composição.</param>
/// <param name="Labels">Etiquetas posicionadas; as em branco aparecem esmaecidas.</param>
/// <param name="IsSinglePaper">Todas as etiquetas ficam no mesmo adesivo ou tag.</param>
public sealed record PaperShape(SizeMm Size, IReadOnlyList<(RectMm Bounds, bool IsBlank)> Labels, bool IsSinglePaper = false)
{
    /// <summary>Quanto do rolo aparece antes e depois da composição.</summary>
    public const double FeedMarginMm = 5;

    /// <summary>Sobra do papel de suporte nas laterais.</summary>
    public const double SideMarginMm = 1.5;

    /// <summary>Área ocupada pelo rolo.</summary>
    public RectMm Liner => new(-SideMarginMm, -FeedMarginMm, Size.Width + (2 * SideMarginMm), Size.Height + (2 * FeedMarginMm));
}

/// <summary>Desenha o rolo, as etiquetas e o resultado da impressão. A unidade do canvas é o milímetro.</summary>
internal static class PaperPainter
{
    private const float CornerMm = 0.9f;
    private const float NeighborGapMm = 3;

    /// <param name="canvas">Canvas em milímetros, com origem no canto da composição.</param>
    /// <param name="paper">Papel a desenhar.</param>
    /// <param name="palette">Cores do tema.</param>
    /// <param name="unit">Uma unidade da tela, em milímetros, para traços de espessura constante.</param>
    public static void DrawPaper(SKCanvas canvas, PaperShape paper, DesignerPalette palette, float unit)
    {
        var liner = ToRect(paper.Liner);
        canvas.Save();
        canvas.ClipRect(liner);
        DrawFading(canvas, liner, liner, palette.Liner, radius: 0);
        DrawNeighbors(canvas, paper, liner);
        canvas.Restore();
        using (var edge = new SKPaint { Color = palette.LinerEdge, StrokeWidth = unit, IsStroke = true, IsAntialias = true })
        {
            edge.Shader = CreateFade(liner, palette.LinerEdge);
            canvas.DrawLine(liner.Left, liner.Top, liner.Left, liner.Bottom, edge);
            canvas.DrawLine(liner.Right, liner.Top, liner.Right, liner.Bottom, edge);
        }

        if (paper.IsSinglePaper)
        {
            DrawSheet(canvas, ToRect(paper.Labels.Select(label => label.Bounds).Aggregate((first, second) => first.Union(second))), isBlank: false, unit);
            DrawCuts(canvas, paper, palette, unit);
            return;
        }

        foreach (var (bounds, isBlank) in paper.Labels)
        {
            DrawSheet(canvas, ToRect(bounds), isBlank, unit);
        }
    }

    /// <summary>Desenha os pontos exatos que a impressora recebe.</summary>
    /// <param name="canvas">Canvas em milímetros.</param>
    /// <param name="image">Pontos da página.</param>
    /// <param name="dotsPerMillimeter">Resolução da impressora.</param>
    /// <param name="pixelsPerMillimeter">Pontos do monitor por milímetro, no zoom atual.</param>
    public static void DrawDots(SKCanvas canvas, SKImage image, double dotsPerMillimeter, double pixelsPerMillimeter)
    {
        // Reduzida, a imagem é suavizada para que traços finos não sumam; ampliada, cada ponto aparece como um quadrado.
        var sampling = pixelsPerMillimeter < dotsPerMillimeter
            ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)
            : new SKSamplingOptions(SKFilterMode.Nearest);
        var target = SKRect.Create((float)(image.Width / dotsPerMillimeter), (float)(image.Height / dotsPerMillimeter));
        using var paint = new SKPaint { BlendMode = SKBlendMode.Multiply };
        canvas.DrawImage(image, target, sampling, paint);
    }

    /// <summary>Converte os pontos de 1 bit em uma imagem de tons de cinza.</summary>
    public static SKImage CreateImage(MonochromeBitmap raster)
    {
        ArgumentNullException.ThrowIfNull(raster);
        var pixels = new byte[raster.Width * raster.Height];
        for (var y = 0; y < raster.Height; y++)
        {
            var row = raster.GetRow(y);
            var line = pixels.AsSpan(y * raster.Width, raster.Width);
            for (var x = 0; x < line.Length; x++)
            {
                line[x] = (row[x >> 3] & (0x80 >> (x & 7))) != 0 ? (byte)0 : (byte)255;
            }
        }

        return SKImage.FromPixelCopy(new SKImageInfo(raster.Width, raster.Height, SKColorType.Gray8, SKAlphaType.Opaque), pixels, raster.Width);
    }

    public static SKRect ToRect(RectMm area) => new((float)area.X, (float)area.Y, (float)area.Right, (float)area.Bottom);

    private static void DrawSheet(SKCanvas canvas, SKRect sheet, bool isBlank, float unit)
    {
        using var shadow = new SKPaint { Color = new SKColor(0, 0, 0, 40), IsAntialias = true };
        shadow.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 1.6f * unit);
        var radius = GetRadius(sheet);
        if (!isBlank)
        {
            var offset = sheet;
            offset.Offset(0, 1.2f * unit);
            canvas.DrawRoundRect(offset, radius, radius, shadow);
        }

        using var fill = new SKPaint { Color = isBlank ? new SKColor(255, 255, 255, 110) : SKColors.White, IsAntialias = true };
        canvas.DrawRoundRect(sheet, radius, radius, fill);
    }

    /// <summary>Linhas e colunas vizinhas do rolo, esmaecidas, para mostrar que o papel continua.</summary>
    private static void DrawNeighbors(SKCanvas canvas, PaperShape paper, SKRect liner)
    {
        var height = (float)paper.Size.Height;
        foreach (var (bounds, _) in paper.Labels)
        {
            if (bounds.Y < RectMm.Tolerance)
            {
                DrawFading(canvas, SKRect.Create((float)bounds.X, -NeighborGapMm - height, (float)bounds.Width, height), liner, SKColors.White.WithAlpha(150), CornerMm);
            }

            if (bounds.Bottom > paper.Size.Height - RectMm.Tolerance)
            {
                DrawFading(canvas, SKRect.Create((float)bounds.X, height + NeighborGapMm, (float)bounds.Width, height), liner, SKColors.White.WithAlpha(150), CornerMm);
            }
        }
    }

    private static void DrawCuts(SKCanvas canvas, PaperShape paper, DesignerPalette palette, float unit)
    {
        using var dash = SKPathEffect.CreateDash([4 * unit, 3 * unit], 0);
        using var line = new SKPaint { Color = palette.LinerEdge, StrokeWidth = unit, IsStroke = true, PathEffect = dash };
        foreach (var (previous, next) in paper.Labels.Zip(paper.Labels.Skip(1)))
        {
            var middle = (float)((previous.Bounds.Bottom + next.Bounds.Y) / 2);
            canvas.DrawLine((float)previous.Bounds.X, middle, (float)previous.Bounds.Right, middle, line);
        }
    }

    private static void DrawFading(SKCanvas canvas, SKRect area, SKRect liner, SKColor color, float radius)
    {
        using var paint = new SKPaint { IsAntialias = true, Shader = CreateFade(liner, color) };
        canvas.DrawRoundRect(area, radius, radius, paint);
    }

    /// <summary>O rolo se desfaz nas pontas, indicando que continua além da tela.</summary>
    private static SKShader CreateFade(SKRect liner, SKColor color)
    {
        var edge = (float)(PaperShape.FeedMarginMm * 0.8) / liner.Height;
        return SKShader.CreateLinearGradient(
            new SKPoint(0, liner.Top),
            new SKPoint(0, liner.Bottom),
            [color.WithAlpha(0), color, color, color.WithAlpha(0)],
            [0, edge, 1 - edge, 1],
            SKShaderTileMode.Clamp);
    }

    private static float GetRadius(SKRect sheet) => Math.Min(CornerMm, Math.Min(sheet.Width, sheet.Height) / 8);
}
