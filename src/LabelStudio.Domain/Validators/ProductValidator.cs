using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Validators;

/// <summary>Regras do cadastro de produtos.</summary>
public static class ProductValidator
{
    public static IReadOnlyList<ValidationIssue> Validate(Product product)
    {
        ArgumentNullException.ThrowIfNull(product);
        var issues = new List<ValidationIssue>();
        if (string.IsNullOrWhiteSpace(product.Name))
        {
            issues.Add(ValidationIssue.Error("product.name.required", "Informe o nome do produto."));
        }

        CheckLength(issues, "product.name.length", "O nome", product.Name, Product.NameMaxLength);
        CheckLength(issues, "product.code.length", "O código", product.Code, Product.CodeMaxLength);
        CheckLength(issues, "product.size.length", "O tamanho", product.Size, Product.SizeMaxLength);
        CheckLength(issues, "product.color.length", "A cor", product.Color, Product.ColorMaxLength);
        CheckLength(issues, "product.barcode.length", "O código de barras", product.Barcode, Product.BarcodeMaxLength);

        if (product.Price is < 0)
        {
            issues.Add(ValidationIssue.Error("product.price.negative", "O preço não pode ser negativo."));
        }
        else if (product.Price > Product.MaxPrice)
        {
            var limit = Product.MaxPrice.ToString("N2", MeasurementText.Culture);
            issues.Add(ValidationIssue.Error("product.price.limit", $"O preço máximo é R$ {limit}."));
        }

        return issues;
    }

    private static void CheckLength(List<ValidationIssue> issues, string code, string field, string value, int maximum)
    {
        if (value.Length > maximum)
        {
            issues.Add(ValidationIssue.Error(code, $"{field} pode ter no máximo {maximum} caracteres."));
        }
    }
}
