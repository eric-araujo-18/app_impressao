using LabelStudio.Domain.Entities;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Validators;

/// <summary>Regras para gravar um modelo de etiqueta.</summary>
public static class LabelTemplateValidator
{
    public static IReadOnlyList<ValidationIssue> Validate(LabelTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var issues = new List<ValidationIssue>(ValidateName(template.Name));
        if (template.Description.Length > LabelTemplate.DescriptionMaxLength)
        {
            issues.Add(ValidationIssue.Error(
                "template.description.length",
                $"A descrição pode ter no máximo {LabelTemplate.DescriptionMaxLength} caracteres."));
        }

        issues.AddRange(LabelDocumentValidator.Validate(template.ToDocument()));
        return issues;
    }

    public static IReadOnlyList<ValidationIssue> ValidateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return [ValidationIssue.Error("template.name.required", "Dê um nome para o modelo.")];
        }

        return name.Trim().Length > LabelTemplate.NameMaxLength
            ? [ValidationIssue.Error("template.name.length", $"O nome pode ter no máximo {LabelTemplate.NameMaxLength} caracteres.")]
            : [];
    }
}
