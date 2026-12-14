using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Editing;
using LabelStudio.Application.Services;
using LabelStudio.Desktop.Controls;
using LabelStudio.Desktop.Services;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Presets;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.ViewModels.Editor;

/// <summary>Tamanho oferecido na lista, predefinido ou gravado pelo usuário.</summary>
public sealed record SizeOption(SizeMm Size, int Columns, string Title, string Usage, bool IsCustom)
{
    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"{Title}. {Usage}";
}

/// <summary>Aba "Etiqueta": tamanho, margens, orientação, quantidade e disposição.</summary>
public sealed partial class LabelPanelViewModel : ObservableObject
{
    private readonly LabelEditingSession _session;
    private readonly PrinterSelection _printers;
    private readonly ISettingsService _settings;
    private readonly NotificationService _notifications;

    public LabelPanelViewModel(
        LabelEditingSession session,
        PrinterSelection printers,
        ISettingsService settings,
        NotificationService notifications)
    {
        _session = session;
        _printers = printers;
        _settings = settings;
        _notifications = notifications;
        session.Changed += (_, _) => Refresh();
        printers.Changed += (_, _) => RefreshPrinter();
        settings.Changed += (_, _) => RefreshSizes();
        RefreshSizes();
        RefreshPrinter();
    }

    // Tamanho

    public IReadOnlyList<SizeOption> Sizes { get; private set; } = [];

    public SizeOption? SelectedSize
    {
        get => Sizes.FirstOrDefault(option => option.Size == _session.Document.LabelSize && option.Columns == Columns);
        set
        {
            if (value is null || (value.Size == _session.Document.LabelSize && value.Columns == Columns))
            {
                return;
            }

            // Tamanho e colunas são uma única escolha para o usuário e, portanto, uma única etapa para desfazer.
            _session.BeginGesture();
            _session.SetLabelSize(value.Size, AdaptElements);
            _session.UpdateComposition(composition => composition with
            {
                Count = value.Columns,
                Arrangement = LabelArrangement.SideBySide,
            });
            _session.EndGesture();
        }
    }

    public bool CanRemoveSize => SelectedSize is { IsCustom: true };

    public double? Width
    {
        get => _session.Document.LabelSize.Width;
        set => SetSize(value, _session.Document.LabelSize.Height);
    }

    public double? Height
    {
        get => _session.Document.LabelSize.Height;
        set => SetSize(_session.Document.LabelSize.Width, value);
    }

    /// <summary>Redimensiona os elementos junto com a etiqueta.</summary>
    [ObservableProperty]
    public partial bool AdaptElements { get; set; } = true;

    public LabelOrientation Orientation
    {
        get => _session.Document.Orientation;
        set => _session.SetOrientation(value, AdaptElements);
    }

    // Margens

    public double? MarginLeft
    {
        get => _session.Document.Margins.Left;
        set => SetMargins(margins => margins with { Left = value ?? 0 });
    }

    public double? MarginTop
    {
        get => _session.Document.Margins.Top;
        set => SetMargins(margins => margins with { Top = value ?? 0 });
    }

    public double? MarginRight
    {
        get => _session.Document.Margins.Right;
        set => SetMargins(margins => margins with { Right = value ?? 0 });
    }

    public double? MarginBottom
    {
        get => _session.Document.Margins.Bottom;
        set => SetMargins(margins => margins with { Bottom = value ?? 0 });
    }

    // Composição

    public int Columns => _session.Document.Composition.Arrangement == LabelArrangement.SideBySide ? Count : 1;

    public int Count
    {
        get => _session.Document.Composition.Count;
        set => _session.UpdateComposition(composition => composition with { Count = value });
    }

    public bool HasManyLabels => Count > 1;

    public LabelArrangement Arrangement
    {
        get => _session.Document.Composition.Arrangement;
        set => _session.UpdateComposition(composition => composition with { Arrangement = value });
    }

    public bool IsStacked => HasManyLabels && Arrangement == LabelArrangement.Stacked;

    public StackedFeed StackedFeed
    {
        get => _session.Document.Composition.StackedFeed;
        set => _session.UpdateComposition(composition => composition with { StackedFeed = value });
    }

    public double? Spacing
    {
        get => _session.Document.Composition.SpacingMm;
        set => _session.UpdateComposition(composition => composition with { SpacingMm = value ?? 0 }, mergeKey: "spacing");
    }

    public double? SideMargin
    {
        get => _session.Document.Composition.SideMarginMm;
        set => _session.UpdateComposition(composition => composition with { SideMarginMm = value ?? 0 }, mergeKey: "side");
    }

    // Uso da largura da impressora

    public bool HasPrintableWidth => _printers.PrintableWidthMm is > 0;

    public bool IsTooWide => _printers.PrintableWidthMm is { } available && UsedWidthMm > available + RectMm.Tolerance;

    /// <summary>Parte da largura útil ocupada, de 0 a 1.</summary>
    public double WidthUsage => _printers.PrintableWidthMm is { } available and > 0 ? Math.Min(1, UsedWidthMm / available) : 0;

    public string WidthUsageText => _printers.PrintableWidthMm is { } available
        ? $"{LengthUnits.FormatLength(UsedWidthMm, Unit)} de {LengthUnits.FormatLength(available, Unit)} disponíveis"
        : LengthUnits.FormatLength(UsedWidthMm, Unit);

    private double UsedWidthMm => CompositionGeometry.GetCompositionSize(_session.Document).Width;

    private LengthUnit Unit => _settings.Current.Unit;

    // Ajustes de impressão guardados no modelo

    public IReadOnlyList<Choice<int?>> Speeds { get; private set; } = [];

    public int? Speed
    {
        get => _session.Preferences.SpeedIps;
        set => _session.SetPreferences(_session.Preferences with { SpeedIps = value });
    }

    public double DarknessMinimum => _printers.Profile?.Darkness?.Minimum ?? 0;

    public double DarknessMaximum => _printers.Profile?.Darkness?.Maximum ?? 30;

    public double? Darkness
    {
        get => _session.Preferences.Darkness;
        set => _session.SetPreferences(_session.Preferences with { Darkness = value is null ? null : (int)value });
    }

    [RelayCommand]
    private async Task SaveSizeAsync()
    {
        var size = new CustomLabelSize(_session.Document.LabelSize, Columns);
        if (SelectedSize is not null)
        {
            _notifications.ShowInfo("Este tamanho já está na lista.");
            return;
        }

        await _settings.UpdateAsync(settings => settings with { CustomSizes = [.. settings.CustomSizes, size] });
        _notifications.ShowSuccess("Tamanho guardado. Ele aparece no começo da lista de tamanhos.");
    }

    [RelayCommand]
    private Task RemoveSizeAsync() => SelectedSize is { IsCustom: true } option
        ? _settings.UpdateAsync(settings => settings with
        {
            CustomSizes = [.. settings.CustomSizes.Where(size => size != new CustomLabelSize(option.Size, option.Columns))],
        })
        : Task.CompletedTask;

    [RelayCommand]
    private void ApplyMarginToAll(double? margin) => _session.SetMargins(Margins.Uniform(margin ?? 0));

    private void SetSize(double? width, double? height)
    {
        if (width is { } validWidth && height is { } validHeight)
        {
            _session.SetLabelSize(new SizeMm(validWidth, validHeight), AdaptElements);
        }
    }

    private void SetMargins(Func<Margins, Margins> change) => _session.SetMargins(change(_session.Document.Margins));

    private void RefreshSizes()
    {
        Sizes =
        [
            .. _settings.Current.CustomSizes.Select(size => CreateOption(size.Size, size.Columns, "Tamanho guardado por você", isCustom: true)),
            .. LabelSizePresets.All.Select(preset => CreateOption(preset.Size, preset.Columns, preset.Usage, isCustom: false)),
        ];
        Refresh();
    }

    private void RefreshPrinter()
    {
        Speeds =
        [
            new(null, "A da impressora"),
            .. (_printers.Profile?.SpeedsIps ?? []).Select(speed => new Choice<int?>(speed, $"{speed} pol./s")),
        ];
        Refresh();
    }

    private SizeOption CreateOption(SizeMm size, int columns, string usage, bool isCustom) => new(
        size,
        columns,
        $"{LengthUnits.FormatSize(size.Width, size.Height, Unit)} · {(columns == 1 ? "1 coluna" : $"{columns} colunas")}",
        usage,
        isCustom);

    private void Refresh() => OnPropertyChanged(string.Empty);
}
