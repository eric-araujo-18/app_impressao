using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Infrastructure.Printers.Common;

/// <summary>Imagem já recortada na área com pontos pretos.</summary>
internal sealed record SceneGraphic(int X, int Y, MonochromeBitmap Bitmap);

/// <summary>Conteúdo de uma página separado pelo modo de envio.</summary>
/// <param name="Barcodes">Códigos que a impressora desenha com comando próprio.</param>
/// <param name="Rectangles">Áreas pretas desenhadas com comando de linha.</param>
/// <param name="Graphics">Restante, enviado como imagem na resolução da cabeça.</param>
internal sealed record DecomposedPage(
    IReadOnlyList<SceneBarcode> Barcodes,
    IReadOnlyList<DotRect> Rectangles,
    IReadOnlyList<SceneGraphic> Graphics);

/// <summary>
/// Decide o que vira comando nativo e o que vira imagem. Comandos nativos apenas somam preto ao papel; por isso itens
/// sobrepostos, em que a ordem de desenho importa, são sempre enviados como imagem.
/// </summary>
internal sealed class SceneDecomposer(ILabelRasterizer rasterizer)
{
    /// <param name="page">Página a separar.</param>
    /// <param name="style">Estilo escolhido pelo usuário.</param>
    /// <param name="canEncode">Indica se a linguagem consegue reproduzir exatamente um código de barras.</param>
    public DecomposedPage Decompose(ScenePage page, NativeOutputStyle style, Func<SceneBarcode, bool> canEncode)
    {
        var items = page.PrintableItems.ToList();
        if (style == NativeOutputStyle.FullGraphic)
        {
            return new DecomposedPage([], [], CreateGraphics(page, [items]));
        }

        var occupied = items.Select(GetOccupiedAreas).ToList();
        var barcodes = new List<SceneBarcode>();
        var rectangles = new List<DotRect>();
        var rasterIndexes = new List<int>();
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var isIsolated = page.Area.Contains(item.Bounds)
                && !occupied.Where((_, other) => other != index).Any(other => Overlaps(occupied[index], other));
            switch (item)
            {
                case SceneBarcode barcode when isIsolated && canEncode(barcode):
                    barcodes.Add(barcode);
                    rectangles.AddRange(barcode.GuardExtensions.Select(barcode.ToPage));
                    break;
                case SceneFill when isIsolated:
                    rectangles.Add(item.Bounds);
                    break;
                case SceneFrame frame when isIsolated:
                    rectangles.AddRange(frame.GetStrokes().Where(stroke => !stroke.IsEmpty));
                    break;
                default:
                    rasterIndexes.Add(index);
                    break;
            }
        }

        var groups = GroupOverlapping(rasterIndexes, occupied).Select(group => group.Select(index => items[index]).ToList()).ToList();
        groups.AddRange(barcodes.Where(barcode => barcode.TextLines.Count > 0).Select(barcode => new List<SceneItem> { GetReadableText(barcode) }));
        return new DecomposedPage(barcodes, rectangles, CreateGraphics(page, groups));
    }

    /// <summary>Números do código como texto comum: a fonte interna da impressora seria diferente da mostrada na tela.</summary>
    private static SceneText GetReadableText(SceneBarcode barcode) => new()
    {
        Bounds = barcode.Bounds,
        Rotation = barcode.Rotation,
        ElementId = barcode.ElementId,
        ContentIndex = barcode.ContentIndex,
        Font = barcode.TextFont!,
        Lines = barcode.TextLines,
    };

    private static IReadOnlyList<DotRect> GetOccupiedAreas(SceneItem item) =>
        item is SceneFrame frame ? frame.GetStrokes() : [item.Bounds];

    private static bool Overlaps(IReadOnlyList<DotRect> first, IReadOnlyList<DotRect> second) =>
        first.Any(area => second.Any(area.Intersects));

    /// <summary>Reúne itens que se tocam direta ou indiretamente, mantendo a ordem de desenho dentro de cada grupo.</summary>
    private static List<List<int>> GroupOverlapping(List<int> indexes, List<IReadOnlyList<DotRect>> occupied)
    {
        var groups = new List<List<int>>();
        foreach (var index in indexes)
        {
            var touching = groups.Where(group => group.Exists(member => Overlaps(occupied[member], occupied[index]))).ToList();
            var merged = touching.SelectMany(group => group).Append(index).Order().ToList();
            groups.RemoveAll(touching.Contains);
            groups.Add(merged);
        }

        return groups;
    }

    private List<SceneGraphic> CreateGraphics(ScenePage page, IEnumerable<List<SceneItem>> groups)
    {
        var graphics = new List<SceneGraphic>();
        foreach (var group in groups.Where(group => group.Count > 0))
        {
            var area = group.Select(item => item.Bounds).Aggregate((union, bounds) => union.Union(bounds)).Intersect(page.Area);
            if (area.IsEmpty)
            {
                continue;
            }

            var bitmap = rasterizer.Rasterize(group, area);
            var ink = bitmap.GetInkBounds();
            if (!ink.IsEmpty)
            {
                graphics.Add(new SceneGraphic(area.X + ink.X, area.Y + ink.Y, bitmap.Crop(ink)));
            }
        }

        return graphics;
    }
}
