using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;
using StockManager.Desktop.Services;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>O que a janela do produto precisa saber antes de abrir.</summary>
/// <param name="Family">Produto a editar, ou um novo.</param>
/// <param name="Categories">Categorias que podem ser escolhidas.</param>
/// <param name="Suggestions">Valores já usados em outros produtos.</param>
/// <param name="Picture">Foto atual.</param>
/// <param name="GeneratesBarcodes">Se a loja numera os produtos sem código de barras.</param>
/// <param name="Today">Dia de hoje, para dizer se a promoção está valendo.</param>
/// <param name="ShowsCosts">Se quem está usando pode ver e alterar o preço de compra.</param>
/// <param name="UsesCategories">Se a loja organiza os produtos em categorias.</param>
public sealed record ProductEditorData(
    ProductFamily Family,
    IReadOnlyList<CategoryOption> Categories,
    CatalogSuggestions Suggestions,
    byte[]? Picture,
    bool GeneratesBarcodes,
    DateOnly Today,
    bool ShowsCosts = true,
    bool UsesCategories = false);

/// <summary>
/// Cadastro de um produto, com as variações. À vista ficam os campos do dia a dia, os mesmos de uma planilha de estoque; os demais ficam em
/// "Mais opções", que já abre quando o produto usa algum deles.
/// </summary>
public sealed partial class ProductEditorViewModel : EditorDialogViewModel<ProductFamily>
{
    private readonly ProductEditorData _data;
    private readonly ProductFamily _original;
    private readonly ICatalogService _catalog;
    private readonly IFilePicker _files;
    private readonly Func<Task<Category?>> _createCategory;
    private byte[]? _newPicture;

    /// <param name="data">Produto e listas de escolha.</param>
    /// <param name="createCategory">Abre o cadastro de categoria e devolve a que foi criada.</param>
    /// <param name="catalog">Catálogo.</param>
    /// <param name="dialogs">Diálogos.</param>
    /// <param name="files">Escolha de arquivos.</param>
    public ProductEditorViewModel(
        ProductEditorData data, Func<Task<Category?>> createCategory, ICatalogService catalog, DialogService dialogs, IFilePicker files)
        : base(dialogs)
    {
        ArgumentNullException.ThrowIfNull(data);
        _data = data;
        _original = data.Family;
        _createCategory = createCategory;
        _catalog = catalog;
        _files = files;
        OnlyVariation = new VariationRowViewModel(_original.Variations.Count == 1 ? _original.Variations[0] : new Product());
        OnlyVariation.PropertyChanged += (_, _) => MarkChanged();
        HasVariations = _original.HasGrid;

        Name = _original.Name;
        Code = _original.Code;
        Description = _original.Description;
        Categories = data.Categories;
        Category = data.Categories.FirstOrDefault(option => option.Id == _original.CategoryId) ?? CategoryOption.None;
        Brand = _original.Brand;
        Manufacturer = _original.Manufacturer;
        Supplier = _original.Supplier;
        Unit = Units.Single(unit => unit.Value == _original.Unit);
        IsFamilyActive = _original.IsActive;
        Cost = _original.Cost;
        Price = _original.Price;
        PromotionalPrice = _original.PromotionalPrice;
        PromotionStartsOn = _original.PromotionStartsOn;
        PromotionEndsOn = _original.PromotionEndsOn;
        MinimumStock = _original.MinimumStock > 0 ? _original.MinimumStock : null;
        MaximumStock = _original.MaximumStock;
        Location = _original.Location;
        WeightKg = _original.WeightKg;
        Dimensions = _original.Dimensions;
        Notes = _original.Notes;
        Picture = PictureFile.Load(data.Picture);
        if (_original.HasGrid && Variations.Count == 0)
        {
            foreach (var variation in _original.Variations)
            {
                AddRow(new VariationRowViewModel(variation));
            }
        }

        ShowFamilyValues();
        ShowsMoreOptions = UsesMoreOptions();
        TrackChanges();
    }

    public override string Title => IsNew ? "Novo produto" : _original.Name;

    public override double Width => 1080;

    public override bool IsTall => true;

    public static IReadOnlyList<Choice<MeasureUnit>> Units { get; } =
        [.. Enum.GetValues<MeasureUnit>().Select(unit => new Choice<MeasureUnit>(unit, unit.ToDisplayName()))];

    public static string ProfitFormula => Profit.Formula;

    public bool IsNew => _original.Id == 0;

    public CatalogSuggestions Suggestions => _data.Suggestions;

    /// <summary>Falso para quem não tem a permissão de ver custos: os campos somem, e os valores gravados ficam como estão.</summary>
    public bool ShowsCosts => _data.ShowsCosts;

    public bool UsesCategories => _data.UsesCategories;

    /// <summary>Mostra os campos menos usados: código interno, categoria, descrição, promoção, foto e outros.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MoreOptionsText))]
    public partial bool ShowsMoreOptions { get; set; }

    public string MoreOptionsText => ShowsMoreOptions ? "Esconder as outras opções" : "Mais opções: código interno, descrição, promoção, foto…";

    /// <summary>A variação de um produto vendido sem tamanhos nem cores.</summary>
    public VariationRowViewModel OnlyVariation { get; }

    public ObservableCollection<VariationRowViewModel> Variations { get; } = [];

    /// <summary>Variações já gravadas têm histórico próprio: com mais de uma, o produto não volta a ser único.</summary>
    public bool CanRemoveGrid => _original.Variations.Count(variation => variation.Id != 0) <= 1;

    public string CodeHint => IsNew ? "Em branco, é numerado ao salvar" : string.Empty;

    public string BarcodeHint => _data.GeneratesBarcodes
        ? "Leia com o leitor ou digite. Em branco, um código interno é gerado ao salvar."
        : "Leia com o leitor ou digite. Pode ficar em branco.";

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial string Code { get; set; }

    [ObservableProperty]
    public partial string Description { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<CategoryOption> Categories { get; private set; }

    [ObservableProperty]
    public partial CategoryOption Category { get; set; }

    [ObservableProperty]
    public partial string Brand { get; set; }

    [ObservableProperty]
    public partial string Manufacturer { get; set; }

    [ObservableProperty]
    public partial string Supplier { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(QuantityDecimals))]
    public partial Choice<MeasureUnit> Unit { get; set; }

    [ObservableProperty]
    public partial bool IsFamilyActive { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProfitText), nameof(IsBelowCost))]
    public partial decimal? Cost { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProfitText), nameof(IsBelowCost))]
    public partial decimal? Price { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PromotionText))]
    public partial decimal? PromotionalPrice { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PromotionText))]
    public partial DateOnly? PromotionStartsOn { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PromotionText))]
    public partial DateOnly? PromotionEndsOn { get; set; }

    [ObservableProperty]
    public partial decimal? MinimumStock { get; set; }

    [ObservableProperty]
    public partial decimal? MaximumStock { get; set; }

    [ObservableProperty]
    public partial string Location { get; set; }

    [ObservableProperty]
    public partial decimal? WeightKg { get; set; }

    [ObservableProperty]
    public partial string Dimensions { get; set; }

    [ObservableProperty]
    public partial string Notes { get; set; }

    [ObservableProperty]
    public partial ImageSource? Picture { get; private set; }

    /// <summary>Aviso ao lado da foto, quando o arquivo escolhido não serve.</summary>
    [ObservableProperty]
    public partial string PictureError { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsOpeningStock), nameof(ShowsBalance))]
    public partial bool HasVariations { get; set; }

    /// <summary>Produto sem grade, ainda não gravado: o estoque digitado entra como estoque inicial.</summary>
    public bool ShowsOpeningStock => !HasVariations && OnlyVariation.IsNew;

    /// <summary>Produto sem grade já gravado: o saldo só muda por entrada, saída ou ajuste, que ficam no histórico.</summary>
    public bool ShowsBalance => !HasVariations && !OnlyVariation.IsNew;

    [ObservableProperty]
    public partial string SizesText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ColorsText { get; set; } = string.Empty;

    /// <summary>O que aconteceu ao gerar as combinações.</summary>
    [ObservableProperty]
    public partial string GridMessage { get; private set; } = string.Empty;

    public int QuantityDecimals => Unit.Value.AllowsFractions() ? 3 : 0;

    /// <summary>Lucro e margem estimados, ou o que falta para calculá-los.</summary>
    public string ProfitText => Profit.Calculate(Cost, Price) is { } profit
        ? $"{BrazilianFormat.Money(profit.Amount)} por unidade, margem de {BrazilianFormat.Percent(profit.MarginPercent)}"
        : "Informe o custo e o preço de venda";

    public bool IsBelowCost => Profit.Calculate(Cost, Price) is { Amount: < 0 };

    public string PromotionText
    {
        get
        {
            if (PromotionalPrice is null)
            {
                return "Sem preço promocional.";
            }

            if (PromotionStartsOn > _data.Today)
            {
                return $"Começa em {BrazilianFormat.Date(PromotionStartsOn)}.";
            }

            return PromotionEndsOn switch
            {
                null => "Vale hoje, sem data para acabar.",
                { } end when end < _data.Today => $"Terminou em {BrazilianFormat.Date(end)}.",
                var end => $"Vale hoje, até {BrazilianFormat.Date(end)}.",
            };
        }
    }

    protected override Task<OperationResult<ProductFamily>> SubmitAsync()
    {
        var rows = HasVariations ? [.. Variations] : new[] { OnlyVariation };
        var opening = rows
            .Where(row => row is { IsNew: true, OpeningStock: > 0 })
            .ToDictionary(row => row.PublicId, row => row.OpeningStock!.Value);
        var family = CreateFamily();
        family.Variations = [.. rows.Select(row => row.ToProduct())];
        if (!HasVariations)
        {
            family.Variations[0].Size = string.Empty;
            family.Variations[0].Color = string.Empty;
            family.Variations[0].Code = Code;
        }

        return _catalog.SaveAsync(family, opening, _newPicture);
    }

    partial void OnPriceChanged(decimal? value) => ShowFamilyValues();

    partial void OnPromotionalPriceChanged(decimal? value) => ShowFamilyValues();

    partial void OnCostChanged(decimal? value) => ShowFamilyValues();

    partial void OnMinimumStockChanged(decimal? value) => ShowFamilyValues();

    partial void OnUnitChanged(Choice<MeasureUnit> value) => ShowFamilyValues();

    partial void OnHasVariationsChanged(bool value)
    {
        // Um produto já gravado leva o saldo e os códigos para a primeira variação da grade.
        if (value && !OnlyVariation.IsNew && Variations.Count == 0)
        {
            AddRow(OnlyVariation);
        }
    }

    protected override bool IsPresentation(string? propertyName) => propertyName is nameof(ShowsMoreOptions) or nameof(MoreOptionsText);

    /// <summary>O produto já usa algum campo das outras opções: elas abrem à vista, para que nada fique escondido.</summary>
    private bool UsesMoreOptions() =>
        Description.Length > 0 || Manufacturer.Length > 0 || Location.Length > 0 || Dimensions.Length > 0
        || MaximumStock is not null || WeightKg is not null || PromotionalPrice is not null || Picture is not null || !IsFamilyActive
        || (UsesCategories && Category?.Id is not null)
        || (_original.HasGrid && _original.Variations.Any(variation =>
            !variation.IsActive || variation.HasOwnCost || variation.HasOwnMinimumStock
            || (variation.HasOwnPrice && variation.PromotionalPrice is not null)));

    [RelayCommand]
    private void ToggleMoreOptions() => ShowsMoreOptions = !ShowsMoreOptions;

    [RelayCommand]
    private async Task AddCategoryAsync()
    {
        if (await _createCategory() is { } created)
        {
            var option = new CategoryOption(created.FullName, created.Id);
            Categories = [.. Categories, option];
            Category = option;
        }
    }

    /// <summary>Inclui as combinações de tamanho e cor que faltam.</summary>
    [RelayCommand]
    private void GenerateVariations()
    {
        var sizes = VariationGrid.Split(SizesText);
        var colors = VariationGrid.Split(ColorsText);
        if (sizes.Count == 0 && colors.Count == 0)
        {
            GridMessage = "Digite os tamanhos, as cores ou os dois, separados por vírgula.";
            return;
        }

        var missing = new Queue<(string Size, string Color)>(
            VariationGrid.GetMissing(sizes, colors, Variations.Select(row => (row.Size, row.Color))));
        if (Variations.Count + missing.Count > ProductFamilyValidator.MaxVariations)
        {
            GridMessage = $"Seriam {Variations.Count + missing.Count} variações, e o limite é de {ProductFamilyValidator.MaxVariations} por produto.";
            return;
        }

        var count = missing.Count;
        foreach (var row in Variations.Where(row => row.Size.Length == 0 && row.Color.Length == 0))
        {
            if (missing.TryDequeue(out var pair))
            {
                (row.Size, row.Color) = pair;
            }
        }

        foreach (var (size, color) in missing)
        {
            AddRow(new VariationRowViewModel(new Product { Size = size, Color = color }));
        }

        GridMessage = count switch
        {
            0 => "Todas essas combinações já estão na lista.",
            1 => "1 variação incluída.",
            _ => $"{count} variações incluídas.",
        };
        MarkChanged();
    }

    [RelayCommand]
    private void AddVariation()
    {
        AddRow(new VariationRowViewModel(new Product()));
        MarkChanged();
    }

    [RelayCommand]
    private void RemoveVariation(VariationRowViewModel row)
    {
        Variations.Remove(row);
        MarkChanged();
    }

    [RelayCommand]
    private void ChoosePicture()
    {
        if (_files.PickFileToOpen("Escolher a foto do produto", PictureFile.Filter) is not { } file)
        {
            return;
        }

        if (PictureFile.Read(file) is { } content)
        {
            _newPicture = content;
            Picture = PictureFile.Load(content);
            PictureError = string.Empty;
        }
        else
        {
            PictureError = "Este arquivo não pôde ser lido como imagem.";
        }
    }

    [RelayCommand]
    private void RemovePicture()
    {
        _newPicture = [];
        Picture = null;
        PictureError = string.Empty;
    }

    private void AddRow(VariationRowViewModel row)
    {
        row.ShowFamilyValues(CreateFamily());
        row.PropertyChanged += (_, _) => MarkChanged();
        Variations.Add(row);
    }

    private void ShowFamilyValues()
    {
        var family = CreateFamily();
        OnlyVariation.ShowFamilyValues(family);
        foreach (var row in Variations)
        {
            row.ShowFamilyValues(family);
        }
    }

    /// <summary>Dados comuns como estão na tela, sem as variações.</summary>
    private ProductFamily CreateFamily()
    {
        var family = _original.CloneWithoutVariations();
        family.Name = Name ?? string.Empty;
        family.Code = Code ?? string.Empty;
        family.Description = Description ?? string.Empty;
        family.CategoryId = Category?.Id;
        family.Category = null;
        family.Brand = Brand ?? string.Empty;
        family.Manufacturer = Manufacturer ?? string.Empty;
        family.Supplier = Supplier ?? string.Empty;
        family.Unit = Unit?.Value ?? _original.Unit;
        family.IsActive = IsFamilyActive;
        family.Cost = Cost;
        family.Price = Price;
        family.PromotionalPrice = PromotionalPrice;
        family.PromotionStartsOn = PromotionStartsOn;
        family.PromotionEndsOn = PromotionEndsOn;
        family.MinimumStock = MinimumStock ?? 0;
        family.MaximumStock = MaximumStock;
        family.Location = Location ?? string.Empty;
        family.WeightKg = WeightKg;
        family.Dimensions = Dimensions ?? string.Empty;
        family.Notes = Notes ?? string.Empty;
        return family;
    }
}
