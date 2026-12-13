using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Printing;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Validators;

/// <summary>Confere se um documento cabe fisicamente na impressora escolhida.</summary>
public static class PrintCompatibilityValidator
{
    /// <summary>Largura útil em vigor: a informada pelo usuário, quando o modelo permite, ou a do modelo.</summary>
    public static double? GetPrintableWidthMm(PrinterProfile profile, PrinterConfiguration printer)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(printer);
        if (profile.AllowsPrintableWidthOverride && printer.PrintableWidthOverrideMm is > 0)
        {
            return printer.PrintableWidthOverrideMm;
        }

        return profile.FindResolution(printer.Dpi)?.PrintableWidthMm;
    }

    public static IReadOnlyList<ValidationIssue> Validate(LabelDocument document, PrinterProfile profile, PrinterConfiguration printer)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(printer);

        var issues = new List<ValidationIssue>();
        ValidateWidth(document, profile, printer, issues);
        ValidateLength(document, profile, printer, issues);
        issues.AddRange(ValidateConfiguration(profile, printer));
        return issues;
    }

    /// <summary>Confere se os ajustes escolhidos existem no modelo, sem depender de um documento.</summary>
    public static IReadOnlyList<ValidationIssue> ValidateConfiguration(PrinterProfile profile, PrinterConfiguration printer)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(printer);

        var issues = new List<ValidationIssue>();
        if (profile.FindLanguage(printer.Language) is null)
        {
            issues.Add(ValidationIssue.Error("printer.language", $"{profile.DisplayName} não aceita a linguagem selecionada."));
        }

        if (profile.Resolutions.Count > 0 && profile.FindResolution(printer.Dpi) is null)
        {
            issues.Add(ValidationIssue.Error("printer.resolution", $"{profile.DisplayName} não possui a resolução de {printer.Dpi} dpi."));
        }

        if (printer.SpeedIps is { } speed && profile.SpeedsIps.Count > 0 && !profile.SpeedsIps.Contains(speed))
        {
            issues.Add(ValidationIssue.Error("printer.speed", $"{profile.DisplayName} não possui a velocidade de {speed} pol./s."));
        }

        if (printer.Darkness is { } darkness && profile.Darkness is { } range && !range.Contains(darkness))
        {
            issues.Add(ValidationIssue.Error("printer.darkness", $"A densidade deve ficar entre {range.Minimum} e {range.Maximum}."));
        }

        if (printer.PostPrint == PostPrintAction.PeelOff && profile.PeelOffHeightMm is null)
        {
            issues.Add(ValidationIssue.Error("printer.peeloff", $"{profile.DisplayName} não oferece o modo Peel Off."));
        }

        if (Math.Abs(printer.OffsetXMm) > PrinterConfiguration.MaxOffsetMm || Math.Abs(printer.OffsetYMm) > PrinterConfiguration.MaxOffsetMm)
        {
            issues.Add(ValidationIssue.Error(
                "printer.offset",
                $"A calibração aceita deslocamentos de até {MeasurementText.Mm(PrinterConfiguration.MaxOffsetMm)}."));
        }

        return issues;
    }

    private static void ValidateWidth(
        LabelDocument document,
        PrinterProfile profile,
        PrinterConfiguration printer,
        List<ValidationIssue> issues)
    {
        var size = CompositionGeometry.GetCompositionSize(document);
        var printable = GetPrintableWidthMm(profile, printer);
        if (printable is { } width && size.Width > width + RectMm.Tolerance)
        {
            issues.Add(ValidationIssue.Error("fit.width", DescribeWidthProblem(document, size.Width, width)));
        }

        if (profile.MediaWidthMm.Minimum is { } minimum && size.Width < minimum - RectMm.Tolerance)
        {
            issues.Add(ValidationIssue.Warning(
                "fit.media.minimum",
                $"A impressora aceita papel a partir de {MeasurementText.Mm(minimum)} de largura. Confira se o rolo tem essa medida."));
        }
    }

    private static string DescribeWidthProblem(LabelDocument document, double required, double printable)
    {
        var composition = document.Composition;
        var isRow = composition is { Count: > 1, Arrangement: LabelArrangement.SideBySide };
        var message = isRow
            ? $"{composition.Count} etiquetas lado a lado ocupam {MeasurementText.Mm(required)}, mas a impressora imprime no máximo {MeasurementText.Mm(printable)} de largura."
            : $"A etiqueta ocupa {MeasurementText.Mm(required)} de largura, mas a impressora imprime no máximo {MeasurementText.Mm(printable)}.";
        if (!isRow)
        {
            return message + " Diminua a largura ou gire a etiqueta.";
        }

        return CountThatFits(document, printable) switch
        {
            0 => message + " Diminua a largura da etiqueta.",
            1 => message + " Use uma etiqueta por composição ou coloque uma abaixo da outra.",
            var fitting => message + $" Use no máximo {fitting} etiquetas lado a lado.",
        };
    }

    private static int CountThatFits(LabelDocument document, double printable)
    {
        for (var count = document.Composition.Count; count > 0; count--)
        {
            var size = CompositionGeometry.GetCompositionSize(document.LabelSize, document.Composition with { Count = count });
            if (size.Width <= printable + RectMm.Tolerance)
            {
                return count;
            }
        }

        return 0;
    }

    private static void ValidateLength(
        LabelDocument document,
        PrinterProfile profile,
        PrinterConfiguration printer,
        List<ValidationIssue> issues)
    {
        var formHeight = CompositionGeometry.GetFormSize(document).Height;
        var limits = profile.LabelHeightMm;
        if (limits.Minimum is { } minimum && formHeight < minimum - RectMm.Tolerance)
        {
            issues.Add(ValidationIssue.Error(
                "fit.height.minimum",
                $"A altura mínima aceita pela impressora é {MeasurementText.Mm(minimum)}; esta etiqueta tem {MeasurementText.Mm(formHeight)}."));
        }

        var longest = Smallest(limits.Maximum, profile.FindResolution(printer.Dpi)?.MaxPrintLengthMm);
        if (longest is { } maximum && formHeight > maximum + RectMm.Tolerance)
        {
            issues.Add(ValidationIssue.Error(
                "fit.height.maximum",
                $"A altura máxima aceita pela impressora é {MeasurementText.Mm(maximum)}; esta etiqueta tem {MeasurementText.Mm(formHeight)}."));
        }

        if (printer.PostPrint == PostPrintAction.PeelOff
            && profile.PeelOffHeightMm is { } peel
            && (formHeight < peel.Minimum || formHeight > peel.Maximum))
        {
            issues.Add(ValidationIssue.Error(
                "fit.height.peeloff",
                $"Com Peel Off a altura deve ficar entre {MeasurementText.Mm(peel.Minimum ?? 0)} e {MeasurementText.Mm(peel.Maximum ?? 0)}."));
        }
    }

    private static double? Smallest(double? first, double? second) =>
        first is null ? second : second is null ? first : Math.Min(first.Value, second.Value);
}
