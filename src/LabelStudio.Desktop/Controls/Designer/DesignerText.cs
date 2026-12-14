using SkiaSharp;

namespace LabelStudio.Desktop.Controls.Designer;

/// <summary>Textos auxiliares da área de desenho, como números das réguas e medidas.</summary>
internal static class DesignerText
{
    private static readonly SKTypeface Regular = SKTypeface.FromFamilyName("Segoe UI");
    private static readonly SKTypeface SemiBold = SKTypeface.FromFamilyName("Segoe UI Semibold") ?? Regular;

    public static SKFont CreateFont(float size, bool isBold = false) => new(isBold ? SemiBold : Regular, size)
    {
        Edging = SKFontEdging.Antialias,
        Subpixel = true,
    };

    public static void Draw(SKCanvas canvas, string text, float x, float y, SKFont font, SKColor color, SKTextAlign align = SKTextAlign.Left)
    {
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        canvas.DrawText(text, x, y, align, font, paint);
    }

    /// <summary>Seta e legenda que mostram por onde o papel sai, desenhadas junto à borda do rolo.</summary>
    /// <param name="canvas">Canvas em unidades da tela.</param>
    /// <param name="edge">Meio da borda do rolo por onde o papel sai.</param>
    /// <param name="inside">Um ponto do rolo do lado de dentro dessa borda.</param>
    /// <param name="color">Cor do texto e da seta.</param>
    public static void DrawFeedDirection(SKCanvas canvas, SKPoint edge, SKPoint inside, SKColor color)
    {
        const string Caption = "saída do papel";
        const float Distance = 11;
        const float ArrowWidth = 12;
        const float HalfArrow = 4.5f;
        var length = SKPoint.Distance(edge, inside);
        if (length <= 0)
        {
            return;
        }

        var direction = new SKPoint((edge.X - inside.X) / length, (edge.Y - inside.Y) / length);
        canvas.Save();
        canvas.Translate(edge.X + (direction.X * Distance), edge.Y + (direction.Y * Distance));
        if (Math.Abs(direction.X) > 0.5f)
        {
            canvas.RotateDegrees(direction.X < 0 ? -90 : 90);
        }

        using var font = CreateFont(11);
        using var stroke = new SKPaint { Color = color, IsStroke = true, StrokeWidth = 1.5f, StrokeCap = SKStrokeCap.Round, IsAntialias = true };
        var left = -(font.MeasureText(Caption) + ArrowWidth) / 2;
        var tip = direction.Y > 0.5f ? HalfArrow : -HalfArrow;
        var wing = tip - (Math.Sign(tip) * 3.5f);
        canvas.DrawLine(left + 3.5f, -tip, left + 3.5f, tip, stroke);
        canvas.DrawLine(left, wing, left + 3.5f, tip, stroke);
        canvas.DrawLine(left + 7, wing, left + 3.5f, tip, stroke);
        Draw(canvas, Caption, left + ArrowWidth, 4, font, color);
        canvas.Restore();
    }

    /// <summary>Texto curto sobre um fundo arredondado.</summary>
    /// <returns>Área ocupada.</returns>
    public static SKRect DrawBadge(SKCanvas canvas, string text, SKPoint position, SKColor background, SKColor foreground, SKSize viewport)
    {
        using var font = CreateFont(11, isBold: true);
        var width = font.MeasureText(text) + 12;
        const float Height = 20;

        // A etiqueta de medidas acompanha o elemento, mas nunca sai da tela.
        var left = Math.Clamp(position.X, 0, Math.Max(0, viewport.Width - width));
        var top = Math.Clamp(position.Y, 0, Math.Max(0, viewport.Height - Height));
        var area = SKRect.Create(left, top, width, Height);
        using var fill = new SKPaint { Color = background, IsAntialias = true };
        canvas.DrawRoundRect(area, 4, 4, fill);
        Draw(canvas, text, area.Left + 6, area.MidY + 4, font, foreground);
        return area;
    }
}
