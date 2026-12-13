using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Validators;

/// <summary>Regras do documento que valem para qualquer impressora.</summary>
public static class LabelDocumentValidator
{
    public const double MinLabelSideMm = 5;
    public const double MaxLabelWidthMm = 300;
    public const double MaxLabelHeightMm = 2300;
    public const double MaxSpacingMm = 100;
    public const int MaxContents = 2000;

    public static IReadOnlyList<ValidationIssue> Validate(LabelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var issues = new List<ValidationIssue>();
        ValidateDimensions(document, issues);
        ValidateComposition(document, issues);
        if (!issues.HasErrors())
        {
            ValidateElements(document, issues);
        }

        return issues;
    }

    private static void ValidateDimensions(LabelDocument document, List<ValidationIssue> issues)
    {
        var size = document.LabelSize;
        if (!IsBetween(size.Width, MinLabelSideMm, MaxLabelWidthMm))
        {
            issues.Add(ValidationIssue.Error(
                "label.width",
                $"A largura da etiqueta deve ficar entre {MeasurementText.Mm(MinLabelSideMm)} e {MeasurementText.Mm(MaxLabelWidthMm)}."));
        }

        if (!IsBetween(size.Height, MinLabelSideMm, MaxLabelHeightMm))
        {
            issues.Add(ValidationIssue.Error(
                "label.height",
                $"A altura da etiqueta deve ficar entre {MeasurementText.Mm(MinLabelSideMm)} e {MeasurementText.Mm(MaxLabelHeightMm)}."));
        }

        var margins = document.Margins;
        if (!(margins.Left >= 0 && margins.Top >= 0 && margins.Right >= 0 && margins.Bottom >= 0))
        {
            issues.Add(ValidationIssue.Error("label.margins.negative", "As margens não podem ser negativas."));
            return;
        }

        var design = document.DesignSize;
        if (margins.Left + margins.Right >= design.Width || margins.Top + margins.Bottom >= design.Height)
        {
            issues.Add(ValidationIssue.Error("label.margins.area", "As margens ocupam toda a etiqueta. Diminua as margens."));
        }
    }

    private static void ValidateComposition(LabelDocument document, List<ValidationIssue> issues)
    {
        var composition = document.Composition;
        if (composition.Count is < CompositionSettings.MinCount or > CompositionSettings.MaxCount)
        {
            issues.Add(ValidationIssue.Error("composition.count", "Escolha uma, duas ou três etiquetas por composição."));
        }

        if (!IsBetween(composition.SpacingMm, 0, MaxSpacingMm))
        {
            issues.Add(ValidationIssue.Error(
                "composition.spacing",
                $"O espaço entre etiquetas deve ficar entre 0 e {MeasurementText.Mm(MaxSpacingMm)}."));
        }

        if (!IsBetween(composition.SideMarginMm, 0, MaxSpacingMm))
        {
            issues.Add(ValidationIssue.Error(
                "composition.sidemargin",
                $"A margem lateral do rolo deve ficar entre 0 e {MeasurementText.Mm(MaxSpacingMm)}."));
        }

        if (document.Contents.Count == 0)
        {
            issues.Add(ValidationIssue.Error("content.empty", "Informe o conteúdo de pelo menos uma etiqueta."));
        }
        else if (document.Contents.Count > MaxContents)
        {
            issues.Add(ValidationIssue.Error(
                "content.limit",
                $"Imprima no máximo {MaxContents} etiquetas diferentes por vez."));
        }
    }

    private static void ValidateElements(LabelDocument document, List<ValidationIssue> issues)
    {
        var visible = document.Elements.Where(element => element.IsVisible).ToList();
        if (visible.Count == 0)
        {
            issues.Add(ValidationIssue.Error("elements.none", "Ative pelo menos um campo para a etiqueta não sair em branco."));
            return;
        }

        var label = RectMm.FromSize(document.DesignSize);
        var content = document.Margins.GetContentArea(document.DesignSize);
        foreach (var element in visible)
        {
            var name = element.Kind.ToDisplayName();
            if (!IsFinite(element.Bounds) || element.WidthMm <= 0 || element.HeightMm <= 0)
            {
                issues.Add(ValidationIssue.Error("element.size", $"{name}: largura e altura devem ser maiores que zero.", element.Id));
                continue;
            }

            if (!label.Contains(element.Bounds))
            {
                issues.Add(ValidationIssue.Error("element.outside", $"{name}: o elemento ultrapassa os limites da etiqueta.", element.Id));
            }
            else if (!element.Kind.IsShape() && !content.Contains(element.Bounds))
            {
                issues.Add(ValidationIssue.Warning("element.margin", $"{name}: o elemento invade a margem da etiqueta.", element.Id));
            }

            var hasText = element.Kind.IsText() || element.Kind == ElementKind.Barcode;
            if (hasText && !IsBetween(element.FontSizePt, LabelElement.MinFontSizePt, LabelElement.MaxFontSizePt))
            {
                issues.Add(ValidationIssue.Error(
                    "element.font",
                    $"{name}: use uma fonte entre {LabelElement.MinFontSizePt} e {LabelElement.MaxFontSizePt} pontos.",
                    element.Id));
            }
        }

        ValidateBarcodeOverlap(visible, issues);
    }

    private static void ValidateBarcodeOverlap(List<LabelElement> visible, List<ValidationIssue> issues)
    {
        foreach (var barcode in visible.Where(element => element.Kind == ElementKind.Barcode))
        {
            var overlapping = visible.Find(other =>
                other.Id != barcode.Id
                && barcode.Bounds.Intersects(other.Bounds)
                && !(other.Kind == ElementKind.Frame && Deflate(other.Bounds, other.StrokeMm).Contains(barcode.Bounds)));
            if (overlapping is not null)
            {
                issues.Add(ValidationIssue.Warning(
                    "barcode.overlap",
                    $"{overlapping.Kind.ToDisplayName()} está sobre o código de barras e pode impedir a leitura.",
                    barcode.Id));
            }
        }
    }

    private static RectMm Deflate(RectMm rect, double amount) =>
        new(rect.X + amount, rect.Y + amount, rect.Width - (2 * amount), rect.Height - (2 * amount));

    private static bool IsFinite(RectMm rect) =>
        double.IsFinite(rect.X) && double.IsFinite(rect.Y) && double.IsFinite(rect.Width) && double.IsFinite(rect.Height);

    private static bool IsBetween(double value, double minimum, double maximum) => value >= minimum && value <= maximum;
}
