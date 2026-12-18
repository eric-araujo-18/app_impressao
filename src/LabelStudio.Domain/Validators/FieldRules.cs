using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Validators;

/// <summary>Conferências que se repetem nos cadastros.</summary>
internal static class FieldRules
{
    public static void Required(List<ValidationIssue> issues, string code, string value, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            issues.Add(ValidationIssue.Error(code, message));
        }
    }

    public static void MaxLength(List<ValidationIssue> issues, string code, string field, string value, int maximum)
    {
        if (value.Length > maximum)
        {
            issues.Add(ValidationIssue.Error(code, $"{field} pode ter no máximo {maximum} caracteres."));
        }
    }

    public static void Amount(List<ValidationIssue> issues, string code, string field, decimal? value, decimal maximum)
    {
        if (value is < 0)
        {
            issues.Add(ValidationIssue.Error(code + ".negative", $"{field} não pode ser negativo."));
        }
        else if (value > maximum)
        {
            issues.Add(ValidationIssue.Error(code + ".limit", $"{field} pode ser no máximo {BrazilianFormat.Money(maximum)}."));
        }
    }

    public static void Quantity(List<ValidationIssue> issues, string code, string field, decimal? value, MeasureUnit unit)
    {
        if (value is < 0)
        {
            issues.Add(ValidationIssue.Error(code + ".negative", $"{field} não pode ser uma quantidade negativa."));
        }
        else if (value > ProductFamily.MaxQuantity)
        {
            issues.Add(ValidationIssue.Error(code + ".limit", $"{field} pode ser no máximo {BrazilianFormat.Quantity(ProductFamily.MaxQuantity)}."));
        }
        else if (value is { } quantity && !IsPreciseEnough(quantity, unit))
        {
            issues.Add(ValidationIssue.Error(code + ".fraction", unit.AllowsFractions()
                ? $"{field} aceita até três casas decimais."
                : $"{field} precisa ser um número inteiro, porque a unidade de medida é \"{unit.ToDisplayName().ToLowerInvariant()}\"."));
        }
    }

    public static bool IsPreciseEnough(decimal quantity, MeasureUnit unit) =>
        decimal.Round(quantity, unit.AllowsFractions() ? 3 : 0) == quantity;
}
