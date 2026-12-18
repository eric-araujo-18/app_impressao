using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Presets;

/// <summary>Cria elementos com tamanhos e fontes iniciais adequados ao espaço disponível na etiqueta.</summary>
public static class ElementFactory
{
    private const double PointsPerMillimeter = 72 / 25.4;

    /// <summary>Altura da caixa em relação ao corpo da fonte, suficiente para acentos e descendentes.</summary>
    private const double BoxHeightFactor = 1.35;

    /// <summary>
    /// Cria um elemento e o coloca na primeira área livre abaixo dos elementos existentes; sem espaço livre, fica no topo
    /// da área útil, onde o usuário o vê e pode arrastá-lo.
    /// </summary>
    public static LabelElement Create(ElementKind kind, SizeMm label, Margins margins, IReadOnlyCollection<LabelElement> existing)
    {
        ArgumentNullException.ThrowIfNull(existing);
        var area = margins.GetContentArea(label);
        if (area.Width < LabelElement.MinSizeMm || area.Height < LabelElement.MinSizeMm)
        {
            area = RectMm.FromSize(label);
        }

        var element = new LabelElement
        {
            Kind = kind,
            Alignment = TextAlignment.Center,
            ZIndex = existing.Count == 0 ? 0 : existing.Max(item => item.ZIndex) + 1,
        };
        ApplyDefaults(element, area);

        element.XMm = area.X + ((area.Width - element.WidthMm) / 2);
        element.YMm = FindFreeRow(element, area, existing);
        element.KeepInside(label);
        return element;
    }

    /// <summary>Altura de caixa recomendada para uma fonte, em milímetros.</summary>
    public static double GetTextBoxHeightMm(double fontSizePt, int lines = 1) =>
        Math.Round(fontSizePt / PointsPerMillimeter * BoxHeightFactor * lines, 2);

    private static void ApplyDefaults(LabelElement element, RectMm area)
    {
        element.WidthMm = area.Width;
        switch (element.Kind)
        {
            case ElementKind.StoreName:
                SetText(element, area, 8, bold: true);
                break;
            case ElementKind.ProductName:
                SetText(element, area, 9, bold: true);
                break;
            case ElementKind.Price:
                SetText(element, area, 16, bold: true);
                element.Prefix = "R$ ";
                break;
            case ElementKind.WholesalePrice:
                SetText(element, area, 10, bold: true);
                element.Prefix = "Atacado R$ ";
                break;
            case ElementKind.ProductCode:
                SetText(element, area, 7, bold: false);
                element.Prefix = "Cód.: ";
                break;
            case ElementKind.Size:
                SetText(element, area, 9, bold: true);
                element.Prefix = "Tam.: ";
                break;
            case ElementKind.Color:
                SetText(element, area, 8, bold: false);
                element.Prefix = "Cor: ";
                break;
            case ElementKind.Brand:
                SetText(element, area, 8, bold: false);
                break;
            case ElementKind.StaticText:
                SetText(element, area, 9, bold: false);
                element.Text = "Texto";
                break;
            case ElementKind.Barcode:
                element.FontSizePt = 7;
                element.HeightMm = Math.Min(12, area.Height);
                break;
            case ElementKind.Line:
                element.HeightMm = 0.25;
                break;
            case ElementKind.Frame:
                element.HeightMm = Math.Min(10, area.Height);
                break;
        }
    }

    private static void SetText(LabelElement element, RectMm area, double fontSize, bool bold)
    {
        // Etiquetas muito baixas recebem fonte proporcional para que o campo novo não ocupe tudo.
        var limit = Math.Max(5, area.Height / 3 * PointsPerMillimeter / BoxHeightFactor);
        element.FontSizePt = Math.Round(Math.Min(fontSize, limit) * 2) / 2;
        element.IsBold = bold;
        element.HeightMm = Math.Min(GetTextBoxHeightMm(element.FontSizePt), area.Height);
    }

    private static double FindFreeRow(LabelElement element, RectMm area, IReadOnlyCollection<LabelElement> existing)
    {
        var occupied = existing
            .Where(item => item.IsVisible && item.Kind != ElementKind.Frame)
            .Select(item => item.Bounds)
            .ToList();
        var candidates = occupied.Select(bounds => bounds.Bottom + 0.5).Prepend(area.Y).Order();
        foreach (var y in candidates)
        {
            var candidate = new RectMm(element.XMm, y, element.WidthMm, element.HeightMm);
            if (candidate.Y >= area.Y - RectMm.Tolerance
                && candidate.Bottom <= area.Bottom + RectMm.Tolerance
                && !occupied.Exists(candidate.Intersects))
            {
                return y;
            }
        }

        return area.Y;
    }
}
