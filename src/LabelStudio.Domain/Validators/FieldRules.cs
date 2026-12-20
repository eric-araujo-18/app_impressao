using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Validators;

/// <summary>Conferências que se repetem nos cadastros.</summary>
internal static class FieldRules
{
    private const int MinPhoneDigits = 10;
    private const int MaxPhoneDigits = 13;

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

    /// <summary>Telefone só com os números: vazio, ou com o DDD.</summary>
    public static void Phone(List<ValidationIssue> issues, string code, string field, string digits)
    {
        if (digits.Length > 0 && digits.Length is < MinPhoneDigits or > MaxPhoneDigits)
        {
            issues.Add(ValidationIssue.Error(code, $"{field} precisa do DDD e do número, como (11) 91234-5678."));
        }
    }

    public static void Email(List<ValidationIssue> issues, string code, string email)
    {
        if (email.Length > 0 && !IsEmail(email))
        {
            issues.Add(ValidationIssue.Error(code, "Confira o e-mail: o formato é nome@empresa.com.br."));
        }
    }

    public static bool IsEmail(string email)
    {
        var at = email.IndexOf('@', StringComparison.Ordinal);
        return at > 0
            && at == email.LastIndexOf('@')
            && !email.Contains(' ', StringComparison.Ordinal)
            && email.IndexOf('.', at) > at + 1
            && email[^1] != '.';
    }
}
