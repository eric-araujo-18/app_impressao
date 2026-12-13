using System.Globalization;
using LabelStudio.Application.DTOs;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>Converte as preferências para pares chave/valor. Valores ausentes ou inválidos voltam ao padrão.</summary>
public static class AppSettingsMapper
{
    private const char ItemSeparator = ';';
    private const char FieldSeparator = 'x';

    public static IReadOnlyDictionary<string, string> ToValues(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Appearance.Theme"] = settings.Theme.ToString(),
            ["General.Unit"] = settings.Unit.ToString(),
            ["Defaults.LabelWidthMm"] = Format(settings.DefaultLabelSize.Width),
            ["Defaults.LabelHeightMm"] = Format(settings.DefaultLabelSize.Height),
            ["Defaults.MarginMm"] = Format(settings.DefaultMarginMm),
            ["Defaults.SpacingMm"] = Format(settings.DefaultSpacingMm),
            ["Defaults.StoreName"] = settings.DefaultStoreName,
            ["Defaults.FontFamily"] = settings.DefaultFontFamily,
            ["Printing.ReviewBeforePrinting"] = settings.ReviewBeforePrinting.ToString(),
            ["Editor.SnapToGuides"] = settings.SnapToGuides.ToString(),
            ["Editor.ShowGrid"] = settings.ShowGrid.ToString(),
            ["Editor.RestoreDraft"] = settings.RestoreDraft.ToString(),
            ["Editor.CustomSizes"] = string.Join(ItemSeparator, settings.CustomSizes.Select(FormatSize)),
        };
    }

    public static AppSettings FromValues(IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var defaults = new AppSettings();
        return new AppSettings
        {
            Theme = ReadEnum(values, "Appearance.Theme", defaults.Theme),
            Unit = ReadEnum(values, "General.Unit", defaults.Unit),
            DefaultLabelSize = new SizeMm(
                ReadDouble(values, "Defaults.LabelWidthMm", defaults.DefaultLabelSize.Width),
                ReadDouble(values, "Defaults.LabelHeightMm", defaults.DefaultLabelSize.Height)),
            DefaultMarginMm = ReadDouble(values, "Defaults.MarginMm", defaults.DefaultMarginMm),
            DefaultSpacingMm = ReadDouble(values, "Defaults.SpacingMm", defaults.DefaultSpacingMm),
            DefaultStoreName = values.GetValueOrDefault("Defaults.StoreName", defaults.DefaultStoreName),
            DefaultFontFamily = ReadText(values, "Defaults.FontFamily", defaults.DefaultFontFamily),
            ReviewBeforePrinting = ReadBoolean(values, "Printing.ReviewBeforePrinting", defaults.ReviewBeforePrinting),
            SnapToGuides = ReadBoolean(values, "Editor.SnapToGuides", defaults.SnapToGuides),
            ShowGrid = ReadBoolean(values, "Editor.ShowGrid", defaults.ShowGrid),
            RestoreDraft = ReadBoolean(values, "Editor.RestoreDraft", defaults.RestoreDraft),
            CustomSizes = ReadSizes(values.GetValueOrDefault("Editor.CustomSizes", string.Empty)),
        };
    }

    private static string Format(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static string FormatSize(CustomLabelSize size) =>
        string.Join(FieldSeparator, Format(size.Size.Width), Format(size.Size.Height), size.Columns.ToString(CultureInfo.InvariantCulture));

    private static List<CustomLabelSize> ReadSizes(string text)
    {
        var sizes = new List<CustomLabelSize>();
        foreach (var item in text.Split(ItemSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = item.Split(FieldSeparator);
            if (fields.Length == 3
                && TryParsePositive(fields[0], out var width)
                && TryParsePositive(fields[1], out var height)
                && int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var columns)
                && columns is >= CompositionSettings.MinCount and <= CompositionSettings.MaxCount)
            {
                sizes.Add(new CustomLabelSize(new SizeMm(width, height), columns));
            }
        }

        return sizes;
    }

    private static bool TryParsePositive(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value > 0 && double.IsFinite(value);

    private static T ReadEnum<T>(IReadOnlyDictionary<string, string> values, string key, T fallback)
        where T : struct, Enum =>
        Enum.TryParse<T>(values.GetValueOrDefault(key), out var parsed) && Enum.IsDefined(parsed) ? parsed : fallback;

    private static double ReadDouble(IReadOnlyDictionary<string, string> values, string key, double fallback) =>
        double.TryParse(values.GetValueOrDefault(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
        && double.IsFinite(parsed)
        && parsed >= 0
            ? parsed
            : fallback;

    private static bool ReadBoolean(IReadOnlyDictionary<string, string> values, string key, bool fallback) =>
        bool.TryParse(values.GetValueOrDefault(key), out var parsed) ? parsed : fallback;

    private static string ReadText(IReadOnlyDictionary<string, string> values, string key, string fallback)
    {
        var text = values.GetValueOrDefault(key);
        return string.IsNullOrWhiteSpace(text) ? fallback : text;
    }
}
