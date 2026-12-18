namespace LabelStudio.Domain.Enums;

/// <summary>Tipo de informação que um elemento da etiqueta apresenta.</summary>
public enum ElementKind
{
    StoreName = 1,
    ProductName = 2,
    ProductCode = 3,
    Price = 4,
    Size = 5,
    Color = 6,
    Barcode = 7,
    Brand = 8,

    /// <summary>Preço de atacado do cadastro do StockManager.</summary>
    WholesalePrice = 9,

    /// <summary>Texto fixo digitado pelo usuário, como "PROMOÇÃO".</summary>
    StaticText = 20,

    /// <summary>Linha ou faixa preenchida.</summary>
    Line = 30,

    /// <summary>Moldura retangular.</summary>
    Frame = 31,
}

/// <summary>Classificação e nomes de exibição dos tipos de elemento.</summary>
public static class ElementKindExtensions
{
    /// <summary>Os campos de dados que toda etiqueta pode apresentar, na ordem de exibição.</summary>
    public static IReadOnlyList<ElementKind> DataFields { get; } =
    [
        ElementKind.StoreName,
        ElementKind.ProductName,
        ElementKind.ProductCode,
        ElementKind.Price,
        ElementKind.WholesalePrice,
        ElementKind.Size,
        ElementKind.Color,
        ElementKind.Barcode,
        ElementKind.Brand,
    ];

    public static bool IsDataField(this ElementKind kind) => kind is >= ElementKind.StoreName and <= ElementKind.WholesalePrice;

    public static bool IsText(this ElementKind kind) =>
        kind is ElementKind.StoreName or ElementKind.ProductName or ElementKind.ProductCode or ElementKind.Price or ElementKind.WholesalePrice
            or ElementKind.Size or ElementKind.Color or ElementKind.Brand or ElementKind.StaticText;

    /// <summary>Campos com valor em dinheiro.</summary>
    public static bool IsPrice(this ElementKind kind) => kind is ElementKind.Price or ElementKind.WholesalePrice;

    public static bool IsShape(this ElementKind kind) => kind is ElementKind.Line or ElementKind.Frame;

    public static string ToDisplayName(this ElementKind kind) => kind switch
    {
        ElementKind.StoreName => "Nome da loja",
        ElementKind.ProductName => "Nome do produto",
        ElementKind.ProductCode => "Código do produto",
        ElementKind.Price => "Preço",
        ElementKind.WholesalePrice => "Preço de atacado",
        ElementKind.Size => "Tamanho",
        ElementKind.Color => "Cor",
        ElementKind.Barcode => "Código de barras",
        ElementKind.Brand => "Marca",
        ElementKind.StaticText => "Texto livre",
        ElementKind.Line => "Linha",
        ElementKind.Frame => "Moldura",
        _ => kind.ToString(),
    };
}
