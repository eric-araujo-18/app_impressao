using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Rendering.Canvas;
using SkiaSharp;

namespace LabelStudio.Rendering.Preview;

/// <inheritdoc cref="ILabelImageWriter"/>
public sealed class LabelImageWriter(ScenePainter painter) : ILabelImageWriter
{
    private const double PointsPerMillimeter = 72 / 25.4;

    public byte[] WritePng(MonochromeBitmap bitmap, PrintResolution resolution)
    {
        ArgumentNullException.ThrowIfNull(bitmap);
        return PngWriter.Write(bitmap, resolution);
    }

    public void WritePdf(LabelScene scene, Stream output)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(output);
        var scale = PointsPerMillimeter / scene.Resolution.DotsPerMillimeter;
        using var document = SKDocument.CreatePdf(output, new SKDocumentPdfMetadata { Title = "Etiquetas", Creator = "LabelStudio" });
        foreach (var page in scene.Pages)
        {
            using var canvas = document.BeginPage((float)(page.WidthDots * scale), (float)(page.HeightDots * scale));
            canvas.Scale((float)scale);
            painter.Draw(canvas, page.PrintableItems);
            document.EndPage();
        }

        document.Close();
    }
}
