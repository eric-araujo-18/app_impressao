using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Editing;
using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Scenes;
using LabelStudio.Desktop.Controls;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace LabelStudio.Desktop.ViewModels.Editor;

/// <summary>Elemento na lista da aba "Aparência".</summary>
public sealed partial class ElementListItem(Guid id) : ObservableObject
{
    public Guid Id => id;

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Glyph { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsVisible { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => Name;
}

/// <summary>Aba "Aparência": fonte, destaque, posição e opções do que está selecionado.</summary>
/// <remarks>Com vários elementos selecionados, mostra os valores do primeiro e aplica as mudanças a todos.</remarks>
public sealed partial class ElementPanelViewModel : ObservableObject
{
    private readonly LabelEditingSession _session;
    private readonly CanvasViewModel _canvas;
    private readonly LabelElement _none = new();

    public ElementPanelViewModel(LabelEditingSession session, CanvasViewModel canvas, IFontCatalog fonts)
    {
        _session = session;
        _canvas = canvas;
        Fonts = fonts.Families;
        session.Changed += (_, _) => Refresh();
        Refresh();
    }

    /// <summary>Pede à tela que leve o foco ao texto livre.</summary>
    public event EventHandler? TextFocusRequested;

    public IReadOnlyList<string> Fonts { get; }

    public ObservableCollection<ElementListItem> Elements { get; } = [];

    public static IReadOnlyList<Choice<BarcodeSymbology>> Symbologies => ContentPanelViewModel.Symbologies;

    public static IReadOnlyList<Choice<ElementHighlight>> Highlights { get; } =
    [
        new(ElementHighlight.None, "Nenhum"),
        new(ElementHighlight.Box, "Moldura"),
        new(ElementHighlight.Inverted, "Fundo preto"),
    ];

    public bool HasSelection => _session.SelectedIds.Count > 0;

    public bool IsSingle => _session.SelectedIds.Count == 1;

    public string Title => _session.SelectedIds.Count switch
    {
        0 => "Nada selecionado",
        1 => First.Kind.ToDisplayName(),
        var count => $"{count} elementos selecionados",
    };

    public string DeleteText => IsSingle && First.Kind.IsDataField() ? "Ocultar" : "Excluir";

    public bool ShowsText => HasSelection && _session.SelectedElements.Any(element => element.Kind.IsText());

    public bool ShowsBarcode => IsSingle && First.Kind == ElementKind.Barcode;

    public bool ShowsFreeText => IsSingle && First.Kind == ElementKind.StaticText;

    public bool ShowsPrefix => IsSingle && First.Kind.IsText() && First.Kind != ElementKind.StaticText;

    public bool ShowsStroke => IsSingle && (First.Kind == ElementKind.Frame || (First.Kind.IsText() && First.Highlight == ElementHighlight.Box));

    // Texto

    public string FontFamily
    {
        get => FirstText.FontFamily;
        set
        {
            if (!string.IsNullOrEmpty(value) && value != FontFamily)
            {
                ChangeText(element => element.FontFamily = value);
            }
        }
    }

    public double? FontSize
    {
        get => FirstText.FontSizePt;
        set
        {
            if (value is { } size)
            {
                Change(element => element.FontSizePt = size, "font");
            }
        }
    }

    public bool IsBold
    {
        get => FirstText.IsBold;
        set => ChangeText(element => element.IsBold = value);
    }

    public bool IsItalic
    {
        get => FirstText.IsItalic;
        set => ChangeText(element => element.IsItalic = value);
    }

    public TextAlignment Alignment
    {
        get => First.Alignment;
        set => Change(element => element.Alignment = value);
    }

    public ElementHighlight Highlight
    {
        get => FirstText.Highlight;
        set => ChangeText(element => element.Highlight = value);
    }

    public bool AutoShrink
    {
        get => FirstText.AutoShrink;
        set => ChangeText(element => element.AutoShrink = value);
    }

    public double? LetterSpacing
    {
        get => FirstText.LetterSpacingPt;
        set => ChangeText(element => element.LetterSpacingPt = value ?? 0, "letter");
    }

    public double? LineSpacing
    {
        get => FirstText.LineSpacing;
        set => ChangeText(element => element.LineSpacing = value ?? 1, "line");
    }

    public string Prefix
    {
        get => First.Prefix;
        set => Change(element => element.Prefix = value, "prefix");
    }

    public string FreeText
    {
        get => First.Text;
        set => Change(element => element.Text = value, "text");
    }

    // Código de barras

    public BarcodeSymbology Symbology
    {
        get => First.Symbology;
        set => Change(element => element.Symbology = value);
    }

    public bool ShowBarcodeText
    {
        get => First.ShowBarcodeText;
        set => Change(element => element.ShowBarcodeText = value);
    }

    /// <summary>Largura da barra mais fina; vazio escolhe a maior que couber.</summary>
    public double? BarcodeModule
    {
        get => First.BarcodeModuleMm;
        set => Change(element => element.BarcodeModuleMm = value, "module");
    }

    /// <summary>Medida real das barras na impressora em uso.</summary>
    public string BarcodeSizeText
    {
        get
        {
            var barcode = _canvas.Page.Items.OfType<SceneBarcode>().FirstOrDefault(item => item.ElementId == First.Id);
            if (barcode is null)
            {
                return "O código não cabe neste espaço ou o valor é inválido.";
            }

            var module = LengthUnits.FormatLength(_canvas.Resolution.ToMillimeters(barcode.ModuleDots), _canvas.Unit);
            var height = LengthUnits.FormatLength(_canvas.Resolution.ToMillimeters(barcode.Bars.Height), _canvas.Unit);
            return $"Barra mais fina: {module}. Altura das barras: {height}.";
        }
    }

    // Formas e posição

    public double? Stroke
    {
        get => First.StrokeMm;
        set => Change(element => element.StrokeMm = value ?? 0.25, "stroke");
    }

    public double MinimumSide => First.MinimumSideMm;

    public double? X
    {
        get => First.XMm;
        set => Change(element => element.XMm = value ?? 0, "x");
    }

    public double? Y
    {
        get => First.YMm;
        set => Change(element => element.YMm = value ?? 0, "y");
    }

    public double? Width
    {
        get => First.WidthMm;
        set => Change(element => element.WidthMm = value ?? element.WidthMm, "width");
    }

    public double? Height
    {
        get => First.HeightMm;
        set => Change(element => element.HeightMm = value ?? element.HeightMm, "height");
    }

    private LabelElement First => _session.SelectedElements is { Count: > 0 } selected ? selected[0] : _none;

    private LabelElement FirstText => _session.SelectedElements.FirstOrDefault(element => element.Kind.IsText()) ?? First;

    public void RequestTextFocus() => TextFocusRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void SelectElement(ElementListItem item)
    {
        if (!item.IsVisible)
        {
            ToggleElement(item);
        }

        _session.Select(item.Id);
    }

    [RelayCommand]
    private void ToggleElement(ElementListItem item) =>
        _session.UpdateElement(item.Id, element => element.IsVisible = !element.IsVisible);

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Delete() => _session.DeleteSelection();

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Duplicate() => _session.DuplicateSelection();

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void BringToFront() => _session.BringSelectionToFront();

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void SendToBack() => _session.SendSelectionToBack();

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Align(AlignmentEdge edge) => _session.AlignSelection(edge);

    [RelayCommand]
    private void Distribute(DistributionAxis axis) => _session.DistributeSelection(axis);

    [RelayCommand]
    private void Arrange() => _session.ArrangeAutomatically();

    internal static string GetGlyph(ElementKind kind) => kind switch
    {
        ElementKind.StoreName => "",
        ElementKind.ProductName => "",
        ElementKind.ProductCode => "",
        ElementKind.Price => "",
        ElementKind.WholesalePrice => "",
        ElementKind.Size => "",
        ElementKind.Color => "",
        ElementKind.Barcode => "",
        ElementKind.Brand => "",
        ElementKind.Line => "",
        ElementKind.Frame => "",
        _ => "",
    };

    private void Change(Action<LabelElement> change, string? mergeKey = null)
    {
        if (HasSelection)
        {
            _session.UpdateSelection(change, mergeKey);
        }
    }

    private void ChangeText(Action<LabelElement> change, string? mergeKey = null) => Change(
        element =>
        {
            if (element.Kind.IsText() || element.Kind == ElementKind.Barcode)
            {
                change(element);
            }
        },
        mergeKey);

    private void Refresh()
    {
        RefreshElements();
        OnPropertyChanged(string.Empty);
        DeleteCommand.NotifyCanExecuteChanged();
        DuplicateCommand.NotifyCanExecuteChanged();
        BringToFrontCommand.NotifyCanExecuteChanged();
        SendToBackCommand.NotifyCanExecuteChanged();
        AlignCommand.NotifyCanExecuteChanged();
    }

    private void RefreshElements()
    {
        var elements = _session.Document.Elements;
        if (!elements.Select(element => element.Id).SequenceEqual(Elements.Select(item => item.Id)))
        {
            Elements.Clear();
            foreach (var element in elements)
            {
                Elements.Add(new ElementListItem(element.Id));
            }
        }

        for (var index = 0; index < elements.Count; index++)
        {
            var element = elements[index];
            var item = Elements[index];
            item.Name = element.Kind == ElementKind.StaticText && !string.IsNullOrWhiteSpace(element.Text)
                ? element.Text.ReplaceLineEndings(" ")
                : element.Kind.ToDisplayName();
            item.Glyph = GetGlyph(element.Kind);
            item.IsVisible = element.IsVisible;
            item.IsSelected = _session.SelectedIds.Contains(element.Id);
        }
    }
}
