using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace LabelStudio.Domain.Entities;

/// <summary>
/// Dados comuns a um produto e a todas as suas variações. O que se vende, se estoca e se etiqueta são as variações
/// (<see cref="Product"/>); um produto sem grade tem uma única, sem tamanho nem cor.
/// </summary>
public sealed class ProductFamily
{
    public const int DescriptionMaxLength = 1000;
    public const int BrandMaxLength = 60;
    public const int ManufacturerMaxLength = 80;
    public const int SupplierMaxLength = 120;
    public const int LocationMaxLength = 60;
    public const int DimensionsMaxLength = 60;
    public const int NotesMaxLength = 1000;
    public const decimal MaxQuantity = 9_999_999.999m;

    public int Id { get; set; }

    public Guid PublicId { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    /// <summary>Código do produto, como "PRD-000001". Em produtos sem grade é o mesmo da única variação.</summary>
    public string Code { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    /// <summary>Categoria ou subcategoria.</summary>
    public int? CategoryId { get; set; }

    public Category? Category { get; set; }

    public string Brand { get; set; } = string.Empty;

    public string Manufacturer { get; set; } = string.Empty;

    /// <summary>Nome do fornecedor, como aparece no cadastro de fornecedores; vazio quando não foi informado.</summary>
    public string Supplier { get; set; } = string.Empty;

    /// <summary>Fornecedor cadastrado com o nome de <see cref="Supplier"/>. É ligado ao gravar, criando o cadastro se for preciso.</summary>
    public int? SupplierId { get; set; }

    public MeasureUnit Unit { get; set; } = MeasureUnit.Unit;

    public bool IsActive { get; set; } = true;

    public decimal? Cost { get; set; }

    public decimal? Price { get; set; }

    public decimal? PromotionalPrice { get; set; }

    /// <summary>Preço para quem compra em quantidade; nulo quando o produto não é vendido no atacado.</summary>
    public decimal? WholesalePrice { get; set; }

    /// <summary>Quantidade, no mesmo item da venda, a partir da qual o atacado vale sozinho; zero quando só vale se o operador escolher.</summary>
    public decimal WholesaleMinimum { get; set; }

    /// <summary>Primeiro dia da promoção; nulo quando ela já começou.</summary>
    public DateOnly? PromotionStartsOn { get; set; }

    /// <summary>Último dia da promoção; nulo quando ela não tem data para acabar.</summary>
    public DateOnly? PromotionEndsOn { get; set; }

    public decimal MinimumStock { get; set; }

    public decimal? MaximumStock { get; set; }

    /// <summary>Onde o produto fica guardado, como "Prateleira B3".</summary>
    public string Location { get; set; } = string.Empty;

    public decimal? WeightKg { get; set; }

    public string Dimensions { get; set; } = string.Empty;

    public int? PictureId { get; set; }

    /// <summary>Observações internas, que não aparecem em etiquetas nem vendas.</summary>
    public string Notes { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    /// <summary>Aumenta a cada gravação; impede que uma edição feita sobre dados antigos apague a de outro aplicativo.</summary>
    public int Version { get; set; }

    public List<Product> Variations { get; set; } = [];

    /// <summary>Verdadeiro quando o produto é vendido em tamanhos ou cores.</summary>
    public bool HasGrid => Variations.Count > 1 || Variations.Any(variation => variation.VariationName.Length > 0);

    public decimal Stock => Variations.Sum(variation => variation.Stock);

    public void Normalize()
    {
        Name = TextCleaner.Line(Name);
        Code = TextCleaner.Line(Code);
        Description = TextCleaner.Paragraph(Description);
        Brand = TextCleaner.Line(Brand);
        Manufacturer = TextCleaner.Line(Manufacturer);
        Supplier = TextCleaner.Line(Supplier);
        Location = TextCleaner.Line(Location);
        Dimensions = TextCleaner.Line(Dimensions);
        Notes = TextCleaner.Paragraph(Notes);
        foreach (var variation in Variations)
        {
            variation.Normalize();
        }
    }

    /// <summary>Repassa às variações tudo o que elas não têm de próprio.</summary>
    public void ApplyToVariations()
    {
        var isSingle = !HasGrid;
        foreach (var variation in Variations)
        {
            variation.Name = Name;
            if (isSingle)
            {
                variation.HasOwnPrice = false;
                variation.HasOwnCost = false;
                variation.HasOwnMinimumStock = false;
            }

            if (!variation.HasOwnPrice)
            {
                variation.Price = Price;
                variation.PromotionalPrice = PromotionalPrice;
            }

            if (!variation.HasOwnCost)
            {
                variation.Cost = Cost;
            }

            if (!variation.HasOwnMinimumStock)
            {
                variation.MinimumStock = MinimumStock;
            }
        }
    }

    /// <summary>Produto sem grade criado no LabelStudio, que só conhece os campos da etiqueta.</summary>
    public static ProductFamily FromLabelData(Product product)
    {
        ArgumentNullException.ThrowIfNull(product);
        var variation = product.Clone();
        variation.Id = 0;
        variation.FamilyId = 0;
        variation.Family = null;
        return new ProductFamily
        {
            Name = product.Name,
            Code = product.Code,
            Brand = product.Brand,
            Price = product.Price,
            Variations = [variation],
        };
    }

    /// <summary>
    /// Recebe uma variação editada no LabelStudio, que só mostra os campos da etiqueta. O nome e a marca valem para o produto inteiro; o
    /// preço só muda o das demais quando o produto não tem grade.
    /// </summary>
    public void ReceiveLabelData(Product edited)
    {
        ArgumentNullException.ThrowIfNull(edited);
        var variation = Variations.Single(candidate => candidate.Id == edited.Id);
        var sharesCode = Variations.Count == 1 && Code == variation.Code;
        Name = edited.Name;
        if (edited.Family is { } family)
        {
            Brand = family.Brand;
        }

        variation.Size = edited.Size;
        variation.Color = edited.Color;
        variation.Barcode = edited.Barcode;
        variation.Code = edited.Code;
        if (sharesCode)
        {
            Code = edited.Code;
        }

        if (Variations.Count == 1)
        {
            variation.HasOwnPrice = false;
            Price = edited.Price;
        }
        else if (edited.Price != variation.Price)
        {
            variation.HasOwnPrice = edited.Price != Price;
            variation.Price = edited.Price;
        }
    }

    /// <summary>Cópia independente, com cópias das variações.</summary>
    public ProductFamily Clone()
    {
        var copy = CloneWithoutVariations();
        foreach (var variation in Variations)
        {
            var copied = variation.Clone();
            copied.Family = copy;
            copy.Variations.Add(copied);
        }

        return copy;
    }

    public ProductFamily CloneWithoutVariations()
    {
        var copy = (ProductFamily)MemberwiseClone();
        copy.Variations = [];
        return copy;
    }

    public bool IsPromotionActive(DateOnly day) =>
        (PromotionStartsOn is null || day >= PromotionStartsOn) && (PromotionEndsOn is null || day <= PromotionEndsOn);

    /// <summary>Preço que vale no dia: o promocional, dentro da validade, ou o de venda.</summary>
    public decimal? GetPrice(Product variation, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(variation);
        return variation.PromotionalPrice is { } promotional && IsPromotionActive(day) ? promotional : variation.Price;
    }

    /// <summary>O preço de atacado vale para o item: o operador o escolheu ou a quantidade chegou ao mínimo do atacado.</summary>
    public bool AppliesWholesale(decimal quantity, bool isChosen) =>
        WholesalePrice is not null && (isChosen || (WholesaleMinimum > 0 && quantity >= WholesaleMinimum));

    /// <summary>
    /// Preço do item na venda. No atacado vale o de atacado, a não ser que o do dia, em promoção, saia mais barato: o cliente sempre paga o
    /// menor dos dois.
    /// </summary>
    public decimal? GetSalePrice(Product variation, DateOnly day, decimal quantity, bool isWholesaleChosen)
    {
        var regular = GetPrice(variation, day);
        return AppliesWholesale(quantity, isWholesaleChosen) && WholesalePrice is { } wholesale ? Math.Min(wholesale, regular ?? wholesale) : regular;
    }

    public static StockLevel GetStockLevel(decimal stock, decimal minimum) => stock switch
    {
        <= 0 => StockLevel.Out,
        _ when minimum > 0 && stock <= minimum => StockLevel.Low,
        _ => StockLevel.Normal,
    };

    public override string ToString() => Name;
}
