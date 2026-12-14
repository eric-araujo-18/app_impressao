using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using SkiaSharp;

namespace LabelStudio.Desktop.Controls.Designer;

/// <summary>Auxílios de edição desenhados sobre o papel: margens, grade, seleção, alças e guias. Nada disso é impresso.</summary>
internal static class DesignerOverlay
{
    private const float HandleSize = 8;
    private const double MinGridDistance = 5;

    public static void Draw(SKCanvas canvas, DesignerFrame frame)
    {
        DrawFeedDirection(canvas, frame);
        DrawLimitText(canvas, frame);
        if (frame.IsEditing)
        {
            foreach (var label in frame.Layout.Labels.Where(label => label.ContentIndex is not null))
            {
                DrawGrid(canvas, frame, label);
                DrawMargins(canvas, frame, label);
                DrawOmissions(canvas, frame, label);
            }
        }

        DrawLabelNumbers(canvas, frame);
        if (frame.IsEditing && frame.Interaction.ActiveLabel is { } active)
        {
            DrawHover(canvas, frame);
            DrawSelection(canvas, frame, active);
            DrawGuides(canvas, frame, active);
            DrawMarquee(canvas, frame);
            DrawMeasures(canvas, frame, active);
        }
    }

    private static SKPaint CreateStroke(SKColor color, float width = 1, SKPathEffect? effect = null) =>
        new() { Color = color, IsStroke = true, StrokeWidth = width, IsAntialias = true, PathEffect = effect };

    /// <summary>Alinha o traço aos pontos do monitor, para que linhas finas fiquem nítidas.</summary>
    private static SKRect Crisp(SKRect area) =>
        new(MathF.Round(area.Left) + 0.5f, MathF.Round(area.Top) + 0.5f, MathF.Round(area.Right) - 0.5f, MathF.Round(area.Bottom) - 0.5f);

    private static void DrawGrid(SKCanvas canvas, DesignerFrame frame, DesignerLabel label)
    {
        if (!frame.ShowGrid)
        {
            return;
        }

        var step = frame.Scale >= MinGridDistance ? 1 : 5;
        var area = frame.ToScreen(label.Bounds);
        using var thin = new SKPaint { Color = frame.Palette.GridLine, StrokeWidth = 1 };
        using var strong = new SKPaint { Color = frame.Palette.Accent.WithAlpha(64), StrokeWidth = 1 };
        for (var x = step; x < label.Bounds.Width; x += step)
        {
            var position = MathF.Round(area.Left + (x * frame.Scale)) + 0.5f;
            canvas.DrawLine(position, area.Top, position, area.Bottom, x % 5 == 0 ? strong : thin);
        }

        for (var y = step; y < label.Bounds.Height; y += step)
        {
            var position = MathF.Round(area.Top + (y * frame.Scale)) + 0.5f;
            canvas.DrawLine(area.Left, position, area.Right, position, y % 5 == 0 ? strong : thin);
        }
    }

    private static void DrawMargins(SKCanvas canvas, DesignerFrame frame, DesignerLabel label)
    {
        var margins = frame.Session.Document.Margins;
        var content = margins.GetContentArea(frame.Session.Document.DesignSize);
        if (margins == default || content.Width <= 0 || content.Height <= 0)
        {
            return;
        }

        using var dash = SKPathEffect.CreateDash([3, 3], 0);
        using var stroke = CreateStroke(frame.Palette.Accent.WithAlpha(110), effect: dash);
        canvas.DrawRect(Crisp(frame.ToScreen(DesignerInteraction.ToView(content, label))), stroke);
    }

    /// <summary>Marca o lugar do elemento que não pôde ser desenhado; o motivo completo está na lista de verificações.</summary>
    private static void DrawOmissions(SKCanvas canvas, DesignerFrame frame, DesignerLabel label)
    {
        foreach (var issue in frame.Omissions.Where(issue => issue.ContentIndex is null || issue.ContentIndex == label.ContentIndex))
        {
            if (frame.Session.Document.Elements.FirstOrDefault(element => element.Id == issue.ElementId && element.IsVisible) is not { } element)
            {
                continue;
            }

            var area = Crisp(frame.ToScreen(DesignerInteraction.ToView(element.Bounds, label)));
            using var fill = new SKPaint { Color = frame.Palette.Danger.WithAlpha(22) };
            using var dash = SKPathEffect.CreateDash([4, 3], 0);
            using var stroke = CreateStroke(frame.Palette.Danger, effect: dash);
            canvas.DrawRect(area, fill);
            canvas.DrawRect(area, stroke);
            DrawOmissionText(canvas, area, issue.Code == "barcode.value" ? "Código inválido" : "Código não cabe", frame.Palette.Danger);
        }
    }

    /// <summary>Escreve o texto inteiro quando há espaço; do contrário, só um ponto de exclamação.</summary>
    private static void DrawOmissionText(SKCanvas canvas, SKRect area, string text, SKColor color)
    {
        using var font = DesignerText.CreateFont(11, isBold: true);
        var shown = font.MeasureText(text) + 8 <= area.Width ? text : "!";
        DesignerText.Draw(canvas, shown, area.MidX, area.MidY + 4, font, color, SKTextAlign.Center);
    }

    /// <summary>Com etiquetas diferentes, mostra o número de cada uma e destaca a que está sendo editada.</summary>
    private static void DrawLabelNumbers(SKCanvas canvas, DesignerFrame frame)
    {
        if (frame.Session.Document.Composition.ContentMode != ContentMode.Individual || frame.Session.Document.Contents.Count < 2)
        {
            return;
        }

        // Em coluna, o número fica ao lado da etiqueta, para não cobrir a de cima, e do lado oposto ao da saída do papel.
        var labels = frame.Layout.Labels;
        var isColumn = labels.Count > 1 && Math.Abs(labels[0].Bounds.X - labels[1].Bounds.X) < RectMm.Tolerance;
        var isOnRight = isColumn && frame.Layout.Rotation == LabelOrientation.Rotated90;
        foreach (var label in labels)
        {
            if (label.ContentIndex is not { } index)
            {
                continue;
            }

            var area = frame.ToScreen(label.Bounds);
            var isActive = index == frame.Session.ActiveContentIndex;
            if (isActive && frame.IsEditing && labels.Count > 1)
            {
                using var outline = CreateStroke(frame.Palette.Accent, 2);
                var around = area;
                around.Inflate(2, 2);
                canvas.DrawRoundRect(around, 6, 6, outline);
            }

            var position = (isColumn, isOnRight) switch
            {
                (true, true) => new SKPoint(area.Right + 10, area.Top),
                (true, false) => new SKPoint(area.Left - 30, area.Top),
                _ => new SKPoint(area.Left, area.Top - 26),
            };
            var (background, foreground) = isActive
                ? (frame.Palette.Accent, SKColors.White)
                : (frame.Palette.BadgeSurface.WithAlpha(150), frame.Palette.BadgeText);
            DesignerText.DrawBadge(canvas, $"{index + 1}", position, background, foreground, frame.Viewport);
        }
    }

    /// <summary>Mostra por onde o papel sai, útil quando a etiqueta é impressa girada.</summary>
    private static void DrawFeedDirection(SKCanvas canvas, DesignerFrame frame)
    {
        var middle = frame.Layout.PageSize.Width / 2;
        DesignerText.DrawFeedDirection(canvas, ToScreen(-PaperShape.FeedMarginMm), ToScreen(0), frame.Palette.Note);

        SKPoint ToScreen(double y)
        {
            var point = frame.ToScreen(frame.Layout.ToView(new RectMm(middle, y, 0, 0)));
            return new SKPoint(point.Left, point.Top);
        }
    }

    private static void DrawLimitText(SKCanvas canvas, DesignerFrame frame)
    {
        if (frame.PrintableWidthMm is not { } printable || frame.Layout.PageSize.Width <= printable + RectMm.Tolerance)
        {
            return;
        }

        var page = frame.Layout.PageSize;
        var corner = frame.ToScreen(frame.Layout.ToView(new RectMm(printable, page.Height, page.Width - printable, 0)));
        DesignerText.DrawBadge(
            canvas,
            $"Limite da impressora: {LengthUnits.FormatLength(printable, frame.Unit)}",
            new SKPoint(corner.Left, corner.Bottom + 6),
            frame.Palette.Danger,
            SKColors.White,
            frame.Viewport);
    }

    private static void DrawHover(SKCanvas canvas, DesignerFrame frame)
    {
        if (frame.Interaction.Hovered is not { } hovered
            || frame.Interaction.IsChanging
            || frame.Session.Document.Elements.FirstOrDefault(element => element.Id == hovered.ElementId) is not { } element)
        {
            return;
        }

        using var stroke = CreateStroke(frame.Palette.Accent.WithAlpha(150));
        canvas.DrawRect(Crisp(frame.ToScreen(DesignerInteraction.ToView(element.Bounds, hovered.Label))), stroke);
    }

    private static void DrawSelection(SKCanvas canvas, DesignerFrame frame, DesignerLabel label)
    {
        using var stroke = CreateStroke(frame.Palette.Accent, 1.5f);
        foreach (var element in frame.Session.SelectedElements)
        {
            canvas.DrawRect(Crisp(frame.ToScreen(DesignerInteraction.ToView(element.Bounds, label))), stroke);
        }

        using var fill = new SKPaint { Color = SKColors.White, IsAntialias = true };
        foreach (var handle in frame.Interaction.Handles)
        {
            var center = frame.ToScreen(new RectMm(handle.X, handle.Y, 0, 0));
            var square = SKRect.Create(MathF.Round(center.Left - (HandleSize / 2)), MathF.Round(center.Top - (HandleSize / 2)), HandleSize, HandleSize);
            canvas.DrawRoundRect(square, 2, 2, fill);
            canvas.DrawRoundRect(square, 2, 2, stroke);
        }
    }

    private static void DrawGuides(SKCanvas canvas, DesignerFrame frame, DesignerLabel label)
    {
        const float Overshoot = 8;
        var area = frame.ToScreen(label.Bounds);
        using var stroke = CreateStroke(new SKColor(0xC2, 0x3A, 0x8B));
        if (frame.Interaction.GuideX is { } guideX)
        {
            var x = MathF.Round(area.Left + ((float)guideX * frame.Scale)) + 0.5f;
            canvas.DrawLine(x, area.Top - Overshoot, x, area.Bottom + Overshoot, stroke);
        }

        if (frame.Interaction.GuideY is { } guideY)
        {
            var y = MathF.Round(area.Top + ((float)guideY * frame.Scale)) + 0.5f;
            canvas.DrawLine(area.Left - Overshoot, y, area.Right + Overshoot, y, stroke);
        }
    }

    private static void DrawMarquee(SKCanvas canvas, DesignerFrame frame)
    {
        if (frame.Interaction.Marquee is not { } marquee)
        {
            return;
        }

        var area = Crisp(frame.ToScreen(marquee));
        using var fill = new SKPaint { Color = frame.Palette.Accent.WithAlpha(28) };
        using var stroke = CreateStroke(frame.Palette.Accent);
        canvas.DrawRect(area, fill);
        canvas.DrawRect(area, stroke);
    }

    /// <summary>Durante o arraste, mostra a posição ou o tamanho ao lado do elemento.</summary>
    private static void DrawMeasures(SKCanvas canvas, DesignerFrame frame, DesignerLabel label)
    {
        if (!frame.Interaction.IsChanging || frame.Session.SelectedElements is not { Count: > 0 } selected)
        {
            return;
        }

        var bounds = ElementArranger.GetBounds([.. selected.Select(element => element.Bounds)]);
        var area = frame.ToScreen(DesignerInteraction.ToView(bounds, label));
        var text = frame.Interaction.IsResizing
            ? LengthUnits.FormatSize(bounds.Width, bounds.Height, frame.Unit)
            : $"{LengthUnits.FormatLength(bounds.X, frame.Unit)}  ·  {LengthUnits.FormatLength(bounds.Y, frame.Unit)}";
        DesignerText.DrawBadge(canvas, text, new SKPoint(area.Left, area.Bottom + 8), frame.Palette.BadgeSurface, frame.Palette.BadgeText, frame.Viewport);
    }
}
