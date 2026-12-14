namespace LabelStudio.Domain.ValueObjects;

/// <summary>Gravidade de um problema encontrado em validações.</summary>
public enum IssueSeverity
{
    /// <summary>Informação útil, sem consequência para a impressão.</summary>
    Info = 0,

    /// <summary>A impressão é possível, mas o resultado merece atenção.</summary>
    Warning = 1,

    /// <summary>Impede a operação.</summary>
    Error = 2,
}

/// <summary>Problema descrito em linguagem simples, pronto para ser mostrado ao usuário.</summary>
/// <param name="Severity">Gravidade.</param>
/// <param name="Code">Identificador estável, usado em testes e logs.</param>
/// <param name="Message">Mensagem em português para o usuário.</param>
/// <param name="ElementId">Elemento relacionado, quando houver.</param>
/// <param name="ContentIndex">Índice da etiqueta relacionada, quando houver.</param>
public sealed record ValidationIssue(
    IssueSeverity Severity,
    string Code,
    string Message,
    Guid? ElementId = null,
    int? ContentIndex = null)
{
    public static ValidationIssue Error(string code, string message, Guid? elementId = null, int? contentIndex = null) =>
        new(IssueSeverity.Error, code, message, elementId, contentIndex);

    public static ValidationIssue Warning(string code, string message, Guid? elementId = null, int? contentIndex = null) =>
        new(IssueSeverity.Warning, code, message, elementId, contentIndex);

    public static ValidationIssue Info(string code, string message, Guid? elementId = null, int? contentIndex = null) =>
        new(IssueSeverity.Info, code, message, elementId, contentIndex);

    public override string ToString() => Message;
}

public static class ValidationIssueExtensions
{
    public static bool HasErrors(this IEnumerable<ValidationIssue> issues) =>
        issues.Any(issue => issue.Severity == IssueSeverity.Error);
}
