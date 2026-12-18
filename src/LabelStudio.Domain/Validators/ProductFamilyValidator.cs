using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Validators;

/// <summary>Regras de um produto com as suas variações. A exclusividade dos códigos depende do banco e é conferida ao gravar.</summary>
public static class ProductFamilyValidator
{
    public const int MaxVariations = 300;
    public const decimal MaxWeightKg = 9999.999m;

    public static IReadOnlyList<ValidationIssue> Validate(ProductFamily family)
    {
        ArgumentNullException.ThrowIfNull(family);
        var issues = new List<ValidationIssue>();
        FieldRules.Required(issues, "product.name.required", family.Name, "Informe o nome do produto.");
        FieldRules.MaxLength(issues, "product.name.length", "O nome", family.Name, Product.NameMaxLength);
        FieldRules.MaxLength(issues, "product.code.length", "O código", family.Code, Product.CodeMaxLength);
        FieldRules.MaxLength(issues, "product.description.length", "A descrição", family.Description, ProductFamily.DescriptionMaxLength);
        FieldRules.MaxLength(issues, "product.brand.length", "A marca", family.Brand, ProductFamily.BrandMaxLength);
        FieldRules.MaxLength(issues, "product.manufacturer.length", "O fabricante", family.Manufacturer, ProductFamily.ManufacturerMaxLength);
        FieldRules.MaxLength(issues, "product.supplier.length", "O fornecedor", family.Supplier, ProductFamily.SupplierMaxLength);
        FieldRules.MaxLength(issues, "product.location.length", "A localização", family.Location, ProductFamily.LocationMaxLength);
        FieldRules.MaxLength(issues, "product.dimensions.length", "As dimensões", family.Dimensions, ProductFamily.DimensionsMaxLength);
        FieldRules.MaxLength(issues, "product.notes.length", "As observações", family.Notes, ProductFamily.NotesMaxLength);
        FieldRules.Amount(issues, "product.price", "O preço", family.Price, Product.MaxPrice);
        FieldRules.Amount(issues, "product.cost", "O custo", family.Cost, Product.MaxPrice);
        FieldRules.Quantity(issues, "product.minimum", "O estoque mínimo", family.MinimumStock, family.Unit);
        FieldRules.Quantity(issues, "product.maximum", "O estoque máximo", family.MaximumStock, family.Unit);
        if (family.MaximumStock is { } maximum && maximum < family.MinimumStock)
        {
            issues.Add(ValidationIssue.Error("product.maximum.order", "O estoque máximo não pode ser menor que o mínimo."));
        }

        if (family.WeightKg is < 0 or > MaxWeightKg)
        {
            issues.Add(ValidationIssue.Error("product.weight.range", "Confira o peso, informado em quilogramas."));
        }

        CheckPromotionalPrice(issues, family.PromotionalPrice, family.Price, "O preço promocional");
        FieldRules.Amount(issues, "product.wholesale", "O preço de atacado", family.WholesalePrice, Product.MaxPrice);
        if (family.WholesalePrice is <= 0)
        {
            issues.Add(ValidationIssue.Error("product.wholesale.value", "O preço de atacado precisa ser maior que zero. Deixe em branco quando não houver."));
        }

        FieldRules.Quantity(issues, "product.wholesale.minimum", "A quantidade para atacado", family.WholesaleMinimum, family.Unit);
        if (family is { PromotionStartsOn: { } start, PromotionEndsOn: { } end } && end < start)
        {
            issues.Add(ValidationIssue.Error("product.promotion.dates", "A promoção termina antes de começar. Confira as datas."));
        }

        ValidateVariations(issues, family);
        return issues;
    }

    /// <summary>Confere um código de barras novo. Os já gravados não passam por aqui, para não impedir a edição do restante.</summary>
    public static ValidationIssue? ValidateBarcode(string barcode)
    {
        ArgumentNullException.ThrowIfNull(barcode);
        foreach (var character in barcode)
        {
            if (character is < ' ' or > '~')
            {
                return ValidationIssue.Error(
                    "product.barcode.character",
                    $"O código de barras não aceita o caractere \"{character}\". Use letras sem acento, números e símbolos comuns.");
            }
        }

        if (Gtin.HasGtinLength(barcode) && !Gtin.IsValid(barcode))
        {
            return ValidationIssue.Error(
                "product.barcode.digit",
                $"O último número do código de barras {barcode} deveria ser {Gtin.ComputeCheckDigit(barcode[..^1])}. Confira se foi digitado certo; "
                    + "códigos próprios da loja não devem ter 8, 12, 13 nem 14 números.");
        }

        return null;
    }

    private static void CheckPromotionalPrice(List<ValidationIssue> issues, decimal? promotional, decimal? price, string field)
    {
        if (promotional is <= 0)
        {
            issues.Add(ValidationIssue.Error("product.promotion.value", $"{field} precisa ser maior que zero."));
        }
        else if (promotional is not null && (price is null || promotional >= price))
        {
            issues.Add(ValidationIssue.Error("product.promotion.price", $"{field} precisa ser menor que o preço de venda."));
        }
    }

    private static void ValidateVariations(List<ValidationIssue> issues, ProductFamily family)
    {
        if (family.Variations.Count == 0)
        {
            issues.Add(ValidationIssue.Error("product.variations.required", "O produto precisa ter pelo menos uma variação."));
            return;
        }

        if (family.Variations.Count > MaxVariations)
        {
            issues.Add(ValidationIssue.Error("product.variations.limit", $"Um produto pode ter no máximo {MaxVariations} variações."));
        }

        foreach (var variation in family.Variations)
        {
            ValidateVariation(issues, family, variation);
        }

        if (family.Variations.Count > 1 && family.Variations.Any(variation => variation.VariationName.Length == 0))
        {
            issues.Add(ValidationIssue.Error("product.variations.unnamed", "Informe o tamanho ou a cor de cada variação."));
        }

        if (FindRepeated(family.Variations, variation => variation.VariationName) is { } name)
        {
            issues.Add(ValidationIssue.Error("product.variations.repeated", $"A variação {name} aparece mais de uma vez."));
        }

        if (FindRepeated(family.Variations, variation => variation.Code) is { } code)
        {
            issues.Add(ValidationIssue.Error("product.code.repeated", $"O código {code} está em mais de uma variação."));
        }

        if (FindRepeated(family.Variations, variation => variation.Barcode) is { } barcode)
        {
            issues.Add(ValidationIssue.Error("product.barcode.repeated", $"O código de barras {barcode} está em mais de uma variação."));
        }
    }

    private static void ValidateVariation(List<ValidationIssue> issues, ProductFamily family, Product variation)
    {
        var name = variation.VariationName.Length == 0 ? "do produto" : $"da variação {variation.VariationName}";
        FieldRules.MaxLength(issues, "product.code.length", $"O código {name}", variation.Code, Product.CodeMaxLength);
        FieldRules.MaxLength(issues, "product.size.length", "O tamanho", variation.Size, Product.SizeMaxLength);
        FieldRules.MaxLength(issues, "product.color.length", "A cor", variation.Color, Product.ColorMaxLength);
        FieldRules.MaxLength(issues, "product.barcode.length", "O código de barras", variation.Barcode, Product.BarcodeMaxLength);
        if (variation.HasOwnPrice)
        {
            FieldRules.Amount(issues, "product.price", $"O preço {name}", variation.Price, Product.MaxPrice);
            CheckPromotionalPrice(issues, variation.PromotionalPrice, variation.Price, $"O preço promocional {name}");
        }

        if (variation.HasOwnCost)
        {
            FieldRules.Amount(issues, "product.cost", $"O custo {name}", variation.Cost, Product.MaxPrice);
        }

        if (variation.HasOwnMinimumStock)
        {
            FieldRules.Quantity(issues, "product.minimum", $"O estoque mínimo {name}", variation.MinimumStock, family.Unit);
        }
    }

    private static string? FindRepeated(IEnumerable<Product> variations, Func<Product, string> selector) => variations
        .Select(selector)
        .Where(value => value.Length > 0)
        .GroupBy(value => value, StringComparer.CurrentCultureIgnoreCase)
        .FirstOrDefault(group => group.Count() > 1)?.Key;
}
