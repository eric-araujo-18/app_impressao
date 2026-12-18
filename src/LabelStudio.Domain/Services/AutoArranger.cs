using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Presets;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Services;

/// <summary>
/// Organização automática: empilha os campos visíveis na ordem em que costumam ser lidos, dividindo a altura conforme a
/// importância de cada um. Fontes, destaques e prefixos escolhidos pelo usuário são mantidos; posições e tamanhos, refeitos.
/// </summary>
public static class AutoArranger
{
    private const double MaxGapMm = 1;
    private const double GapRatio = 0.02;

    /// <summary>Altura relativa e altura máxima de uma faixa, esta em proporção à largura útil.</summary>
    private readonly record struct RowRule(double Weight, double MaxHeightRatio);

    private sealed record Row(IReadOnlyList<LabelElement> Elements, RowRule Rule);

    /// <summary>Devolve cópias dos elementos reposicionadas; os ocultos e a ordem de sobreposição não mudam.</summary>
    public static IReadOnlyList<LabelElement> Arrange(IReadOnlyList<LabelElement> elements, SizeMm label, Margins margins)
    {
        ArgumentNullException.ThrowIfNull(elements);
        var copies = elements.Select(element => element.Clone()).ToList();
        var area = margins.GetContentArea(label);
        if (area.Width < LabelElement.MinSizeMm || area.Height < LabelElement.MinSizeMm)
        {
            area = RectMm.FromSize(label);
        }

        var visible = copies.Where(element => element.IsVisible).ToList();
        var frames = visible.Where(element => element.Kind == ElementKind.Frame).ToList();
        if (frames.Count > 0)
        {
            foreach (var frame in frames)
            {
                frame.Bounds = area;
            }

            var inset = frames.Max(frame => frame.StrokeMm) + 0.5;
            area = new RectMm(
                area.X + inset,
                area.Y + inset,
                Math.Max(LabelElement.MinSizeMm, area.Width - (2 * inset)),
                Math.Max(LabelElement.MinSizeMm, area.Height - (2 * inset)));
        }

        PlaceRows(CreateRows(visible), area);
        foreach (var element in copies)
        {
            element.KeepInside(label);
        }

        return copies;
    }

    private static List<Row> CreateRows(List<LabelElement> visible)
    {
        var rows = new List<Row>();
        AddEach(ElementKind.StaticText, new RowRule(1.3, 0.2));
        AddEach(ElementKind.StoreName, new RowRule(1, 0.13));
        AddEach(ElementKind.Brand, new RowRule(0.9, 0.11));
        AddEach(ElementKind.Line, new RowRule(0, 1));
        AddEach(ElementKind.ProductName, new RowRule(1.7, 0.24));

        // Tamanho e cor são curtos e cabem lado a lado.
        List<LabelElement> details = [.. Find(ElementKind.Size), .. Find(ElementKind.Color)];
        if (details.Count > 0)
        {
            rows.Add(new Row(details, new RowRule(1.2, 0.15)));
        }

        AddEach(ElementKind.Price, new RowRule(2.2, 0.28));
        AddEach(ElementKind.WholesalePrice, new RowRule(1.3, 0.17));
        AddEach(ElementKind.Barcode, new RowRule(3.2, 0.42));
        AddEach(ElementKind.ProductCode, new RowRule(0.9, 0.09));
        return rows;

        IEnumerable<LabelElement> Find(ElementKind kind) => visible.Where(element => element.Kind == kind);

        void AddEach(ElementKind kind, RowRule rule) => rows.AddRange(Find(kind).Select(element => new Row([element], rule)));
    }

    private static void PlaceRows(List<Row> rows, RectMm area)
    {
        if (rows.Count == 0)
        {
            return;
        }

        var gap = Math.Min(MaxGapMm, area.Height * GapRatio);
        var fixedHeight = rows.Where(row => row.Rule.Weight == 0).Sum(row => GetLineThickness(row.Elements[0]));
        var available = Math.Max(0, area.Height - (gap * (rows.Count - 1)) - fixedHeight);
        var totalWeight = rows.Sum(row => row.Rule.Weight);
        var heights = rows
            .Select(row => row.Rule.Weight == 0
                ? GetLineThickness(row.Elements[0])
                : Math.Min(available * row.Rule.Weight / totalWeight, area.Width * row.Rule.MaxHeightRatio))
            .ToList();

        // A sobra das faixas que atingiram a altura máxima vira espaço igual entre elas, inclusive acima e abaixo.
        var spare = Math.Max(0, area.Height - heights.Sum() - (gap * (rows.Count - 1)));
        var extra = spare / (rows.Count + 1);
        var y = area.Y + extra;
        for (var index = 0; index < rows.Count; index++)
        {
            PlaceRow(rows[index], new RectMm(area.X, y, area.Width, heights[index]));
            y += heights[index] + gap + extra;
        }
    }

    private static void PlaceRow(Row row, RectMm area)
    {
        var count = row.Elements.Count;
        var gap = count > 1 ? Math.Min(MaxGapMm, area.Width * GapRatio) : 0;
        var width = (area.Width - (gap * (count - 1))) / count;
        for (var index = 0; index < count; index++)
        {
            var element = row.Elements[index];
            element.Bounds = new RectMm(
                Round(area.X + (index * (width + gap))),
                Round(area.Y),
                Round(width),
                Math.Max(element.MinimumSideMm, Round(area.Height)));
            if (element.Kind.IsText())
            {
                element.Alignment = TextAlignment.Center;
                element.FontSizePt = GetFontSize(element.Kind, area.Height);
            }
        }
    }

    /// <summary>O nome do produto costuma ser longo: a fonte é calculada para duas linhas sempre que elas ficarem legíveis.</summary>
    private static double GetFontSize(ElementKind kind, double heightMm)
    {
        const double MinReadablePt = 6;
        var single = heightMm / ElementFactory.GetTextBoxHeightMm(1);
        var size = kind == ElementKind.ProductName && single / 2 >= MinReadablePt ? single / 2 : single;
        return Math.Clamp(Math.Floor(size * 2) / 2, LabelElement.MinFontSizePt, LabelElement.MaxFontSizePt);
    }

    private static double GetLineThickness(LabelElement line) => Math.Min(line.WidthMm, line.HeightMm);

    private static double Round(double value) => Math.Round(value, 2);
}
