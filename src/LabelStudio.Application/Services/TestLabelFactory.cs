using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>
/// Etiqueta de teste e calibração. A moldura fica a exatamente 2 mm de cada borda e a régua mede 20 mm: com uma régua comum
/// o usuário confere posição e escala. Usa os mesmos elementos das etiquetas normais e passa pelo mesmo caminho de impressão.
/// </summary>
public static class TestLabelFactory
{
    public const string DocumentName = "Etiqueta de teste";
    public const string BarcodeValue = "TESTE-123";
    public const double RulerLengthMm = 20;

    private const double Padding = 1.5;

    public static LabelDocument Create(string printerName, PrintResolution resolution, SizeMm size)
    {
        var frame = new RectMm(
            CalibrationCalculator.FrameDistanceMm,
            CalibrationCalculator.FrameDistanceMm,
            Math.Max(1, size.Width - (2 * CalibrationCalculator.FrameDistanceMm)),
            Math.Max(1, size.Height - (2 * CalibrationCalculator.FrameDistanceMm)));
        var inner = new RectMm(frame.X + Padding, frame.Y + Padding, frame.Width - (2 * Padding), frame.Height - (2 * Padding));
        List<LabelElement> elements =
        [
            new() { Kind = ElementKind.Frame, Bounds = frame, StrokeMm = 0.25 },
        ];

        if (inner is { Width: >= 10, Height: >= 4 })
        {
            AddContent(elements, inner, $"{printerName} · {resolution}");
        }

        for (var index = 0; index < elements.Count; index++)
        {
            elements[index].ZIndex = index;
        }

        return new LabelDocument
        {
            Name = DocumentName,
            LabelSize = size,
            Margins = Margins.Uniform(Math.Min(1, Math.Min(size.Width, size.Height) / 10)),
            Elements = elements,
            Contents = [new LabelContent { ProductName = DocumentName, Barcode = BarcodeValue }],
        };
    }

    private static void AddContent(List<LabelElement> elements, RectMm inner, string details)
    {
        var y = inner.Y;
        elements.Add(CreateText("LabelStudio", new RectMm(inner.X, y, inner.Width, 4), 9, isBold: true));
        y += 4;

        if (inner.Bottom - y >= 3)
        {
            elements.Add(CreateText(details, new RectMm(inner.X, y, inner.Width, 3), 6.5, isBold: false));
            y += 3.5;
        }

        if (inner.Bottom - y >= 4 && inner.Width >= RulerLengthMm)
        {
            AddRuler(elements, inner, y);
            y += 4.5;
        }

        if (inner.Bottom - y >= 6 && inner.Width >= 24)
        {
            elements.Add(new LabelElement
            {
                Kind = ElementKind.Barcode,
                Bounds = new RectMm(inner.X, y, inner.Width, Math.Min(inner.Bottom - y, 18)),
                Alignment = TextAlignment.Center,
                FontSizePt = 7,
                BarcodeSource = BarcodeDataSource.BarcodeField,
            });
        }
    }

    private static void AddRuler(List<LabelElement> elements, RectMm inner, double y)
    {
        var x = inner.X + ((inner.Width - RulerLengthMm) / 2);
        elements.Add(CreateText($"{RulerLengthMm} mm", new RectMm(x, y, RulerLengthMm, 2.75), 6, isBold: false));
        elements.Add(new LabelElement { Kind = ElementKind.Line, Bounds = new RectMm(x, y + 3.25, RulerLengthMm, 0.25) });
        elements.Add(new LabelElement { Kind = ElementKind.Line, Bounds = new RectMm(x, y + 2.5, 0.25, 1.75) });
        elements.Add(new LabelElement { Kind = ElementKind.Line, Bounds = new RectMm(x + RulerLengthMm - 0.25, y + 2.5, 0.25, 1.75) });
    }

    private static LabelElement CreateText(string text, RectMm bounds, double fontSize, bool isBold) => new()
    {
        Kind = ElementKind.StaticText,
        Text = text,
        Bounds = bounds,
        FontSizePt = fontSize,
        IsBold = isBold,
        Alignment = TextAlignment.Center,
    };
}
