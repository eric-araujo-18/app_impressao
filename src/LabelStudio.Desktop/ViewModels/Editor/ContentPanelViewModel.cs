using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Editing;
using LabelStudio.Application.Interfaces.Barcodes;
using LabelStudio.Application.Services;
using LabelStudio.Desktop.Services;
using LabelStudio.Desktop.ViewModels.Dialogs;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.ViewModels.Editor;

/// <summary>Uma etiqueta na lista de etiquetas diferentes.</summary>
public sealed partial class LabelListItem(int index) : ObservableObject
{
    public int Index => index;

    public string Number => $"{index + 1}";

    [ObservableProperty]
    public partial string Description { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"Etiqueta {Number}: {Description}";
}

/// <summary>Aba "Dados": produtos, campos visíveis e valores de cada etiqueta.</summary>
public sealed partial class ContentPanelViewModel : ObservableObject
{
    private readonly LabelEditingSession _session;
    private readonly IBarcodeEncoder _encoder;
    private readonly IProductService _products;
    private readonly DialogService _dialogs;
    private readonly NotificationService _notifications;
    private readonly AccessGuard _guard;
    private bool _isRefreshing;

    public ContentPanelViewModel(
        LabelEditingSession session,
        IBarcodeEncoder encoder,
        IProductService products,
        DialogService dialogs,
        NotificationService notifications,
        AccessGuard guard)
    {
        _guard = guard;
        _session = session;
        _encoder = encoder;
        _products = products;
        _dialogs = dialogs;
        _notifications = notifications;
        Fields = [.. ElementKindExtensions.DataFields.Select(kind => new ContentFieldViewModel(kind, session, notifications))];
        session.Changed += (_, _) => Refresh();
        Refresh();
    }

    /// <summary>Pede à tela que abra a formatação do elemento selecionado.</summary>
    public event EventHandler? FormattingRequested;

    /// <summary>Pede à tela que leve o foco ao valor de um campo.</summary>
    public event EventHandler<ElementKind>? FocusRequested;

    public IReadOnlyList<ContentFieldViewModel> Fields { get; }

    /// <summary>Etiquetas da lista, quando cada uma tem dados próprios.</summary>
    public ObservableCollection<LabelListItem> Labels { get; } = [];

    public static IReadOnlyList<Choice<BarcodeSymbology>> Symbologies { get; } =
        [.. Enum.GetValues<BarcodeSymbology>().Select(symbology => new Choice<BarcodeSymbology>(symbology, symbology.ToDisplayName()))];

    public ContentMode Mode
    {
        get => _session.Document.Composition.ContentMode;
        set => _session.UpdateComposition(composition => composition with { ContentMode = value });
    }

    public bool IsIndividual => Mode == ContentMode.Individual;

    public string ActiveLabelTitle => IsIndividual ? $"Dados da etiqueta {_session.ActiveContentIndex + 1}" : "Dados da etiqueta";

    public string LabelCountText => Labels.Count == 1 ? "1 etiqueta" : $"{Labels.Count} etiquetas";

    public LabelListItem? SelectedLabel
    {
        get => IsIndividual && _session.ActiveContentIndex < Labels.Count ? Labels[_session.ActiveContentIndex] : null;
        set
        {
            if (!_isRefreshing && value is not null)
            {
                _session.ActivateContent(value.Index);
            }
        }
    }

    // Código de barras

    public bool HasBarcode => BarcodeElement is { IsVisible: true };

    public BarcodeSymbology Symbology
    {
        get => BarcodeElement?.Symbology ?? BarcodeSymbology.Automatic;
        set => UpdateBarcode(element => element.Symbology = value);
    }

    /// <summary>Codifica o código interno do produto em vez do campo de código de barras.</summary>
    public bool UsesProductCode
    {
        get => BarcodeElement?.BarcodeSource == BarcodeDataSource.ProductCode;
        set => UpdateBarcode(element => element.BarcodeSource = value ? BarcodeDataSource.ProductCode : BarcodeDataSource.BarcodeField);
    }

    /// <summary>Formato que será usado e o valor completo, com o dígito verificador.</summary>
    public string BarcodeStatus { get; private set; } = string.Empty;

    private LabelElement? BarcodeElement => _session.Document.Elements.FirstOrDefault(element => element.Kind == ElementKind.Barcode);

    public void RequestFocus(ElementKind kind) => FocusRequested?.Invoke(this, kind);

    [RelayCommand]
    private async Task PickProductsAsync()
    {
        var picker = new ProductPickerDialogViewModel(_products, canAppend: IsIndividual && _session.Document.Contents.Any(content => !content.IsProductEmpty));
        if (await _dialogs.ShowAsync(picker) is { } selection)
        {
            _session.FillWith(selection.Contents, selection.Append);
        }
    }

    [RelayCommand]
    private async Task SaveAsProductAsync()
    {
        var content = _session.ActiveContent;
        if (content.IsProductEmpty)
        {
            _notifications.ShowInfo("Preencha os dados da etiqueta antes de cadastrar o produto.");
            return;
        }

        var product = new Product
        {
            Name = content.ProductName,
            Code = content.ProductCode,
            Price = content.Price,
            Size = content.Size,
            Color = content.Color,
            Barcode = content.Barcode,
        };
        await _guard.RunAsync(AccessRight.EditProducts, "cadastrar produtos", async () =>
        {
            if (await _dialogs.ShowAsync(new ProductDialogViewModel(product, _products)) is { } saved)
            {
                _session.UpdateActiveContent(current => LabelContent.FromProduct(saved, current.StoreName));
                _notifications.ShowSuccess($"{saved.Name} foi cadastrado.");
            }
        });
    }

    [RelayCommand]
    private void AddLabel() => _session.AddEmptyContent();

    [RelayCommand]
    private void DuplicateLabel() => _session.DuplicateContent(_session.ActiveContentIndex);

    [RelayCommand]
    private void RemoveLabel() => _session.RemoveContent(_session.ActiveContentIndex);

    [RelayCommand]
    private void MoveLabelUp() => _session.MoveContent(_session.ActiveContentIndex, -1);

    [RelayCommand]
    private void MoveLabelDown() => _session.MoveContent(_session.ActiveContentIndex, 1);

    /// <summary>Seleciona o elemento do campo e abre a formatação dele, ativando-o se necessário.</summary>
    [RelayCommand]
    private void Format(ContentFieldViewModel field)
    {
        field.IsActive = true;
        _session.Select(_session.Document.Elements.Where(element => element.Kind == field.Kind).Select(element => element.Id));
        FormattingRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void AddElement(ElementKind kind)
    {
        _session.AddElement(kind);
        FormattingRequested?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateBarcode(Action<LabelElement> change)
    {
        if (BarcodeElement is { } element)
        {
            _session.UpdateElement(element.Id, change);
        }
    }

    private void Refresh()
    {
        _isRefreshing = true;
        RefreshLabels();
        RefreshBarcodeStatus();
        foreach (var field in Fields)
        {
            field.Refresh();
        }

        OnPropertyChanged(string.Empty);
        _isRefreshing = false;
    }

    private void RefreshLabels()
    {
        var contents = IsIndividual ? _session.Document.Contents : [];
        while (Labels.Count > contents.Count)
        {
            Labels.RemoveAt(Labels.Count - 1);
        }

        for (var index = 0; index < contents.Count; index++)
        {
            if (index == Labels.Count)
            {
                Labels.Add(new LabelListItem(index));
            }

            Labels[index].IsEmpty = contents[index].IsProductEmpty;
            Labels[index].Description = contents[index].IsProductEmpty ? "Sem dados" : contents[index].Describe();
        }
    }

    private void RefreshBarcodeStatus()
    {
        BarcodeStatus = string.Empty;
        var problem = string.Empty;
        if (BarcodeElement is { IsVisible: true } element
            && ElementTextResolver.GetBarcodeValue(element, _session.ActiveContent) is { Length: > 0 } value)
        {
            var validation = _encoder.Validate(element.Symbology, value);
            if (validation.IsValid)
            {
                var symbology = _encoder.Resolve(element.Symbology, value).ToDisplayName();
                BarcodeStatus = validation.NormalizedValue == value ? symbology : $"{symbology}: {validation.NormalizedValue}";
            }
            else
            {
                problem = validation.Message;
            }
        }

        Fields[^1].SetProblem(problem);
    }
}
