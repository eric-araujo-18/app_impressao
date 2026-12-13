using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.DTOs;

/// <summary>Resultado de uma operação, com mensagens prontas para o usuário.</summary>
public record OperationResult(bool Succeeded, IReadOnlyList<ValidationIssue> Issues)
{
    public static OperationResult Success { get; } = new(true, []);

    /// <summary>Primeiro erro, ou texto vazio quando a operação deu certo.</summary>
    public string ErrorMessage =>
        Issues.FirstOrDefault(issue => issue.Severity == IssueSeverity.Error)?.Message ?? string.Empty;

    public static OperationResult Failure(IReadOnlyList<ValidationIssue> issues) => new(false, issues);

    public static OperationResult Failure(string code, string message) => new(false, [ValidationIssue.Error(code, message)]);
}

/// <summary>Resultado de uma operação que devolve um valor quando dá certo.</summary>
public sealed record OperationResult<T>(bool Succeeded, T? Value, IReadOnlyList<ValidationIssue> Issues)
    : OperationResult(Succeeded, Issues);

/// <summary>Criação de resultados com valor, com inferência de tipo.</summary>
public static class Operation
{
    public static OperationResult<T> Success<T>(T value) => new(true, value, []);

    public static OperationResult<T> Failure<T>(IReadOnlyList<ValidationIssue> issues) => new(false, default, issues);

    public static OperationResult<T> Failure<T>(string code, string message) =>
        new(false, default, [ValidationIssue.Error(code, message)]);
}
