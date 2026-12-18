using System.Globalization;
using LabelStudio.Application.DTOs;
using LabelStudio.Domain.Enums;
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
            ["Store.TradeName"] = settings.Store.TradeName,
            ["Store.Document"] = settings.Store.Document,
            ["Store.Phone"] = settings.Store.Phone,
            ["Store.WhatsApp"] = settings.Store.WhatsApp,
            ["Store.Address"] = settings.Store.Address,
            ["Store.LogoId"] = settings.Store.LogoId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            ["Sales.MaxDiscountPercent"] = settings.Store.MaxDiscountPercent.ToString(CultureInfo.InvariantCulture),
            ["Sales.PaymentMethods"] = string.Join(ItemSeparator, settings.Store.PaymentMethods),
            ["Stock.AllowsNegative"] = settings.Store.AllowsNegativeStock.ToString(),
            ["Stock.GeneratesBarcodes"] = settings.Store.GeneratesBarcodes.ToString(),
            ["Catalog.UsesCategories"] = settings.Store.UsesCategories.ToString(),
            ["Receipt.Paper"] = settings.Store.ReceiptPaper.ToString(),
            ["Receipt.Message"] = settings.Store.ReceiptMessage,
            ["Backup.Folder"] = settings.Store.BackupFolder,
            ["Backup.Frequency"] = settings.Store.BackupFrequency.ToString(),
            ["Backup.Keep"] = settings.Store.BackupsToKeep.ToString(CultureInfo.InvariantCulture),
            ["Users.EmployeePermissions"] = string.Join(ItemSeparator, settings.Store.EmployeePermissions),
            ["Users.LockAfterMinutes"] = settings.Store.LockAfterMinutes.ToString(CultureInfo.InvariantCulture),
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
            Store = ReadStore(values, defaults.Store),
        };
    }

    private static StoreSettings ReadStore(IReadOnlyDictionary<string, string> values, StoreSettings defaults) => new()
    {
        TradeName = values.GetValueOrDefault("Store.TradeName", string.Empty),
        Document = values.GetValueOrDefault("Store.Document", string.Empty),
        Phone = values.GetValueOrDefault("Store.Phone", string.Empty),
        WhatsApp = values.GetValueOrDefault("Store.WhatsApp", string.Empty),
        Address = values.GetValueOrDefault("Store.Address", string.Empty),
        LogoId = ReadInteger(values, "Store.LogoId"),
        MaxDiscountPercent = ReadPercent(values, "Sales.MaxDiscountPercent", defaults.MaxDiscountPercent),
        PaymentMethods = ReadPaymentMethods(values.GetValueOrDefault("Sales.PaymentMethods"), defaults.PaymentMethods),
        AllowsNegativeStock = ReadBoolean(values, "Stock.AllowsNegative", defaults.AllowsNegativeStock),
        GeneratesBarcodes = ReadBoolean(values, "Stock.GeneratesBarcodes", defaults.GeneratesBarcodes),
        UsesCategories = ReadBoolean(values, "Catalog.UsesCategories", defaults.UsesCategories),
        ReceiptPaper = ReadEnum(values, "Receipt.Paper", defaults.ReceiptPaper),

        // Vazia é uma escolha da loja; só a falta da configuração usa o texto padrão.
        ReceiptMessage = values.GetValueOrDefault("Receipt.Message", defaults.ReceiptMessage),
        BackupFolder = values.GetValueOrDefault("Backup.Folder", string.Empty),
        BackupFrequency = ReadEnum(values, "Backup.Frequency", defaults.BackupFrequency),
        BackupsToKeep = Math.Clamp(ReadInteger(values, "Backup.Keep") ?? defaults.BackupsToKeep, 1, StoreSettings.MaxBackupsToKeep),
        EmployeePermissions = ReadPermissions(values, "Users.EmployeePermissions", defaults.EmployeePermissions),
        LockAfterMinutes = Math.Clamp(ReadInteger(values, "Users.LockAfterMinutes") ?? defaults.LockAfterMinutes, 0, StoreSettings.MaxLockAfterMinutes),
    };

    /// <summary>Uma lista vazia é válida: a loja pode não liberar nada aos funcionários. Só a falta da configuração usa o padrão.</summary>
    private static IReadOnlyList<AccessRight> ReadPermissions(IReadOnlyDictionary<string, string> values, string key, IReadOnlyList<AccessRight> fallback)
    {
        if (!values.TryGetValue(key, out var text))
        {
            return fallback;
        }

        return
        [
            .. text.Split(ItemSeparator, StringSplitOptions.RemoveEmptyEntries)
                .Select(name => Enum.TryParse<AccessRight>(name, out var permission) && Enum.IsDefined(permission) ? permission : (AccessRight?)null)
                .OfType<AccessRight>()
                .Where(permission => !permission.IsAdministratorOnly())
                .Distinct(),
        ];
    }

    /// <summary>Uma lista sem nenhuma modalidade válida impediria vender: nesse caso valem todas.</summary>
    private static IReadOnlyList<PaymentMethod> ReadPaymentMethods(string? text, IReadOnlyList<PaymentMethod> fallback)
    {
        var methods = (text ?? string.Empty)
            .Split(ItemSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(name => Enum.TryParse<PaymentMethod>(name, out var method) && Enum.IsDefined(method) ? method : (PaymentMethod?)null)
            .OfType<PaymentMethod>()
            .Distinct()
            .ToList();
        return methods.Count == 0 ? fallback : methods;
    }

    private static decimal ReadPercent(IReadOnlyDictionary<string, string> values, string key, decimal fallback) =>
        decimal.TryParse(values.GetValueOrDefault(key), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) && parsed is >= 0 and <= 100
            ? parsed
            : fallback;

    private static int? ReadInteger(IReadOnlyDictionary<string, string> values, string key) =>
        int.TryParse(values.GetValueOrDefault(key), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;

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
