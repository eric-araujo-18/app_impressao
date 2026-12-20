using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.Controls;
using StockManager.Desktop.Services;

namespace StockManager.Desktop.ViewModels;

/// <summary>Movimentação de estoque como aparece na lista.</summary>
public sealed record MovementRow(StockMovement Movement)
{
    public DateTime OccurredAtUtc => Movement.OccurredAtUtc;

    public string ProductName => Movement.Product?.FullName ?? string.Empty;

    public string Code => Movement.Product?.Code ?? string.Empty;

    public string Kind => Movement.Kind.ToDisplayName();

    public BadgeTone Tone => Movement.Quantity switch
    {
        > 0 => BadgeTone.Success,
        _ when Movement.Kind is StockMovementKind.Loss or StockMovementKind.Damage => BadgeTone.Danger,
        _ => BadgeTone.Neutral,
    };

    public string Quantity => BrazilianFormat.SignedQuantity(Movement.Quantity);

    public string Balance => BrazilianFormat.Quantity(Movement.Balance);

    public string Reason => Movement.Reason;

    public string Notes => Movement.Notes;

    /// <summary>Número da nota fiscal ou de outro documento da entrada.</summary>
    public string Document => Movement.Document;

    public string Origin => Movement.Origin.ToDisplayName();

    public string User => Movement.RegisteredBy;

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"{Movement}, {ProductName}";
}

/// <summary>Histórico do estoque. É só de consulta: movimentações não são alteradas nem apagadas.</summary>
public sealed partial class MovementsViewModel : ListPageViewModel<MovementRow>
{
    private readonly IStockService _stock;
    private readonly SheetExporter _sheets;

    public MovementsViewModel(IStockService stock, SheetExporter sheets, PageServices services, TimeProvider clock)
        : base(services, new ListNoun("movimentação", "movimentações", IsFeminine: true))
    {
        _stock = stock;
        _sheets = sheets;
        Period = new PeriodFilter(clock, PeriodKind.Last30Days);
        Period.Changed += (_, _) => ApplyFilters();
        Kind = Kinds[0];
    }

    public static IReadOnlyList<Choice<StockMovementKind?>> Kinds { get; } =
    [
        new(null, "Todos os tipos"),
        .. Enum.GetValues<StockMovementKind>().Select(kind => new Choice<StockMovementKind?>(kind, kind.ToDisplayName())),
    ];

    public PeriodFilter Period { get; }

    [ObservableProperty]
    public partial Choice<StockMovementKind?> Kind { get; set; }

    /// <summary>Produto a que a lista está restrita, quando ela foi aberta a partir dele.</summary>
    [ObservableProperty]
    public partial string OnlyText { get; private set; } = string.Empty;

    private int? FamilyId { get; set; }

    private int? ProductId { get; set; }

    protected override bool HasFilters => Period.IsChanged || Kind != Kinds[0] || OnlyText.Length > 0;

    public void ShowFamily(ProductFamily family)
    {
        ArgumentNullException.ThrowIfNull(family);
        Show(family.Id, null, family.Name);
    }

    public void ShowProduct(Product product)
    {
        ArgumentNullException.ThrowIfNull(product);
        Show(null, product.Id, product.FullName);
    }

    protected override object GetKey(MovementRow item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Movement.Id;
    }

    protected override async Task<PagedResult<MovementRow>> FetchAsync(PageRequest page)
    {
        var found = await _stock.GetMovementsAsync(CreateFilter(), page);
        return new PagedResult<MovementRow>([.. found.Items.Select(movement => new MovementRow(movement))], found.TotalCount);
    }

    protected override async Task<bool> HasHiddenItemsAsync() =>
        (await _stock.GetMovementsAsync(new MovementFilter(), new PageRequest(0, 1))).TotalCount > 0;

    private MovementFilter CreateFilter() => new()
    {
        Text = SearchText,
        Period = Period.Range,
        Kind = Kind?.Value,
        FamilyId = FamilyId,
        ProductId = ProductId,
    };

    /// <summary>Grava as movimentações em planilha, com a pesquisa, o período e o tipo escolhidos.</summary>
    [RelayCommand]
    private async Task ExportAsync() => await _sheets.ExportAsync(new ExportRequest(ExportKind.Movements) { Movements = CreateFilter() });

    protected override void ResetFilters()
    {
        Period.Reset();
        Kind = Kinds[0];
        ClearProduct();
    }

    private void Show(int? familyId, int? productId, string name)
    {
        ChangeFilters(() =>
        {
            SearchText = string.Empty;
            Kind = Kinds[0];
            Period.Option = PeriodFilter.Options[0];
            FamilyId = familyId;
            ProductId = productId;
            OnlyText = name;
        });
        Services.Navigation.GoTo(StorePage.Movements);
    }

    private void ClearProduct()
    {
        FamilyId = null;
        ProductId = null;
        OnlyText = string.Empty;
    }

    partial void OnKindChanged(Choice<StockMovementKind?> value) => ApplyFilters();

    /// <summary>Volta a mostrar as movimentações de todos os produtos.</summary>
    [RelayCommand]
    private void ShowAll() => ChangeFilters(ClearProduct);
}
