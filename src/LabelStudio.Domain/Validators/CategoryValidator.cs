using LabelStudio.Domain.Entities;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Validators;

/// <summary>Regras de uma categoria. Nome repetido e níveis dependem do banco e são conferidos ao gravar.</summary>
public static class CategoryValidator
{
    public static IReadOnlyList<ValidationIssue> Validate(Category category)
    {
        ArgumentNullException.ThrowIfNull(category);
        var issues = new List<ValidationIssue>();
        FieldRules.Required(issues, "category.name.required", category.Name, "Informe o nome da categoria.");
        FieldRules.MaxLength(issues, "category.name.length", "O nome", category.Name, Category.NameMaxLength);
        if (category.Id != 0 && category.ParentId == category.Id)
        {
            issues.Add(ValidationIssue.Error("category.parent.self", "Uma categoria não pode pertencer a ela mesma."));
        }

        return issues;
    }
}
