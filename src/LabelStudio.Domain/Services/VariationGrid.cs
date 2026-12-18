namespace LabelStudio.Domain.Services;

/// <summary>Criação de variações a partir das listas de tamanhos e de cores.</summary>
public static class VariationGrid
{
    private static readonly char[] Separators = [',', ';', '\n', '\r', '\t'];

    /// <summary>Separa uma lista digitada, como "P, M, G", sem repetir valores que só mudam em maiúsculas ou minúsculas.</summary>
    public static IReadOnlyList<string> Split(string? text) =>
    [
        .. (text ?? string.Empty)
            .Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.CurrentCultureIgnoreCase),
    ];

    /// <summary>Combinações de tamanho e cor que ainda não existem, na ordem em que foram digitadas.</summary>
    /// <param name="sizes">Tamanhos; vazio quando o produto só varia na cor.</param>
    /// <param name="colors">Cores; vazio quando o produto só varia no tamanho.</param>
    /// <param name="existing">Variações que o produto já tem.</param>
    public static IReadOnlyList<(string Size, string Color)> GetMissing(
        IReadOnlyList<string> sizes, IReadOnlyList<string> colors, IEnumerable<(string Size, string Color)> existing)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        ArgumentNullException.ThrowIfNull(colors);
        ArgumentNullException.ThrowIfNull(existing);
        if (sizes.Count == 0 && colors.Count == 0)
        {
            return [];
        }

        var known = existing.Select(pair => GetKey(pair.Size, pair.Color)).ToHashSet();
        IReadOnlyList<string> none = [string.Empty];
        return
        [
            .. (sizes.Count > 0 ? sizes : none)
                .SelectMany(size => (colors.Count > 0 ? colors : none).Select(color => (size, color)))
                .Where(pair => known.Add(GetKey(pair.size, pair.color))),
        ];
    }

    private static string GetKey(string size, string color) =>
        $"{size.Trim().ToUpperInvariant()}\n{color.Trim().ToUpperInvariant()}";
}
