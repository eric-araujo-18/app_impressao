using LabelStudio.Application.Scenes;
using LabelStudio.Barcode.Generators;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Rendering.Canvas;
using LabelStudio.Rendering.Fonts;
using LabelStudio.Rendering.Layout;

namespace LabelStudio.UnitTests.Support;

/// <summary>Motor de renderização real, compartilhado para não recarregar as fontes a cada teste.</summary>
internal static class Engine
{
    public static FontProvider Fonts { get; } = new();

    public static ZxingBarcodeEncoder Barcodes { get; } = new();

    public static LabelLayoutEngine Layout { get; } = new(Fonts, Barcodes);

    public static LabelRasterizer Rasterizer { get; } = new(Fonts);

    /// <summary>Imagem de 1 bit da primeira composição, como sairia na impressora.</summary>
    public static MonochromeBitmap Render(LabelDocument document, PrintResolution? resolution = null) =>
        Rasterizer.Rasterize(Layout.LayoutComposition(document, resolution ?? PrintResolution.Dpi203).Pages[0]);
}
