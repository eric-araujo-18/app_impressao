using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using SkiaSharp;

namespace LabelStudio.Desktop.Controls.Designer;

/// <summary>Divisões de uma régua adequadas ao zoom.</summary>
/// <param name="StepMm">Distância entre os números.</param>
/// <param name="Divisions">Partes em que cada intervalo é dividido.</param>
internal readonly record struct RulerScale(double StepMm, int Divisions)
{
    private const double MinNumberDistance = 38;
    private const double MinTickDistance = 4;

    public static RulerScale Choose(LengthUnit unit, double unitsPerMillimeter)
    {
        double[] steps = unit == LengthUnit.Inch ? [0.125, 0.25, 0.5, 1, 2, 5, 10] : [1, 2, 5, 10, 20, 50, 100, 200, 500];
        var factor = unit == LengthUnit.Inch ? LengthUnits.GetMillimeters(unit) : 1;
        var step = steps.FirstOrDefault(candidate => candidate * factor * unitsPerMillimeter >= MinNumberDistance, steps[^1]);
        int[] divisions = unit == LengthUnit.Inch ? [8, 4, 2] : [10, 5, 2];
        var division = divisions.FirstOrDefault(parts => step * factor * unitsPerMillimeter / parts >= MinTickDistance, 1);
        return new RulerScale(step * factor, division);
    }
}

/// <summary>Réguas com origem no canto da etiqueta ativa, na unidade escolhida pelo usuário.</summary>
internal static class RulerPainter
{
    public const float Thickness = 22;

    public static void Draw(SKCanvas canvas, DesignerFrame frame)
    {
        var palette = frame.Palette;
        var label = frame.Interaction.ActiveLabel ?? frame.Layout.Labels[0];
        var origin = frame.ToScreen(label.Bounds);
        using var background = new SKPaint { Color = palette.Ruler };
        using var border = new SKPaint { Color = palette.Border, StrokeWidth = 1 };
        canvas.DrawRect(0, 0, frame.Viewport.Width, Thickness, background);
        canvas.DrawRect(0, 0, Thickness, frame.Viewport.Height, background);
        DrawSelection(canvas, frame, label);

        var scale = RulerScale.Choose(frame.Unit, frame.Scale);
        DrawTicks(canvas, frame, scale, origin.Left, frame.Viewport.Width, label.Bounds.Width, isVertical: false);
        DrawTicks(canvas, frame, scale, origin.Top, frame.Viewport.Height, label.Bounds.Height, isVertical: true);

        canvas.DrawRect(0, 0, Thickness, Thickness, background);
        canvas.DrawLine(0, Thickness - 0.5f, frame.Viewport.Width, Thickness - 0.5f, border);
        canvas.DrawLine(Thickness - 0.5f, 0, Thickness - 0.5f, frame.Viewport.Height, border);
        using var font = DesignerText.CreateFont(9.5f);
        DesignerText.Draw(canvas, LengthUnits.GetSuffix(frame.Unit), Thickness / 2, 14.5f, font, palette.RulerText, SKTextAlign.Center);
    }

    /// <summary>Faixa colorida com a posição e o tamanho do que está selecionado.</summary>
    private static void DrawSelection(SKCanvas canvas, DesignerFrame frame, DesignerLabel label)
    {
        var selected = frame.Session.SelectedElements;
        if (!frame.IsEditing || selected.Count == 0)
        {
            return;
        }

        var bounds = frame.ToScreen(DesignerInteraction.ToView(ElementArranger.GetBounds([.. selected.Select(element => element.Bounds)]), label));
        using var highlight = new SKPaint { Color = frame.Palette.AccentSoft };
        canvas.DrawRect(bounds.Left, 0, bounds.Width, Thickness, highlight);
        canvas.DrawRect(0, bounds.Top, Thickness, bounds.Height, highlight);
    }

    private static void DrawTicks(SKCanvas canvas, DesignerFrame frame, RulerScale scale, float origin, float length, double labelLength, bool isVertical)
    {
        var text = frame.Palette.RulerText;
        using var font = DesignerText.CreateFont(9.5f);
        using var tick = new SKPaint { StrokeWidth = 1 };
        var tickMm = scale.StepMm / scale.Divisions;
        var first = (int)Math.Floor((Thickness - origin) / (tickMm * frame.Scale));
        var last = (int)Math.Ceiling((length - origin) / (tickMm * frame.Scale));
        for (var index = first; index <= last; index++)
        {
            var millimeters = index * tickMm;
            var isInside = millimeters >= -RectMm.Tolerance && millimeters <= labelLength + RectMm.Tolerance;
            var position = MathF.Round(origin + ((float)millimeters * frame.Scale)) + 0.5f;
            var isNumbered = index % scale.Divisions == 0;
            var isHalf = scale.Divisions % 2 == 0 && index % (scale.Divisions / 2) == 0;
            var size = isNumbered ? 9 : isHalf ? 6 : 4;
            var color = isInside ? text : text.WithAlpha(90);
            tick.Color = color;
            if (isVertical)
            {
                canvas.DrawLine(Thickness - size, position, Thickness, position, tick);
            }
            else
            {
                canvas.DrawLine(position, Thickness - size, position, Thickness, tick);
            }

            if (isNumbered)
            {
                DrawNumber(canvas, LengthUnits.FromMillimeters(millimeters, frame.Unit), position, font, color, isVertical);
            }
        }
    }

    private static void DrawNumber(SKCanvas canvas, double value, float position, SKFont font, SKColor color, bool isVertical)
    {
        var text = Math.Round(value, 3).ToString("0.###", MeasurementText.Culture);
        if (!isVertical)
        {
            DesignerText.Draw(canvas, text, position + 3, 10, font, color);
            return;
        }

        canvas.Save();
        canvas.Translate(10, position - 3);
        canvas.RotateDegrees(-90);
        DesignerText.Draw(canvas, text, 0, 0, font, color);
        canvas.Restore();
    }
}
