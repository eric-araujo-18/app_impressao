using System.Globalization;
using System.Text;

namespace LabelStudio.Infrastructure.Persistence;

/// <summary>Texto normalizado para pesquisar sem diferenciar acentos nem maiúsculas, algo que o SQLite não faz sozinho.</summary>
internal static class SearchText
{
    public const string LikeEscape = "\\";

    private const char FieldSeparator = '\n';

    public static string Join(params ReadOnlySpan<string> fields)
    {
        var text = new StringBuilder();
        foreach (var field in fields)
        {
            if (text.Length > 0)
            {
                text.Append(FieldSeparator);
            }

            text.Append(Normalize(field));
        }

        return text.ToString();
    }

    public static string Normalize(string text)
    {
        var normalized = new StringBuilder(text.Length);
        foreach (var character in text.Trim().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                normalized.Append(char.ToUpperInvariant(character));
            }
        }

        return normalized.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Um padrão LIKE para cada palavra digitada; todas precisam ser encontradas, em qualquer ordem.</summary>
    public static IReadOnlyList<string> GetLikePatterns(string? query) =>
        string.IsNullOrWhiteSpace(query)
            ? []
            : [.. Normalize(query)
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                .Select(word => $"%{Escape(word)}%")];

    private static string Escape(string word) => word
        .Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
        .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
        .Replace("_", LikeEscape + "_", StringComparison.Ordinal);
}
