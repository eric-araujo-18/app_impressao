using System.Collections.Concurrent;
using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Domain.Entities;
using SkiaSharp;

namespace LabelStudio.Rendering.Fonts;

/// <summary>Fonte pronta para desenhar; negrito e itálico são sintetizados quando a família não os possui.</summary>
internal sealed record ResolvedTypeface(SKTypeface Typeface, bool NeedsEmbolden, bool NeedsSlant);

/// <summary>Catálogo das fontes instaladas no Windows, com substituição previsível para as ausentes.</summary>
public sealed class FontProvider : IFontCatalog
{
    private static readonly string[] PreferredFallbacks = [LabelElement.DefaultFontFamily, "Segoe UI", "Tahoma", "Verdana"];

    private readonly Dictionary<string, string> _installed;
    private readonly ConcurrentDictionary<(string Family, bool IsBold, bool IsItalic), ResolvedTypeface> _typefaces = new();
    private readonly ConcurrentDictionary<(int CodePoint, bool IsBold, bool IsItalic), ResolvedTypeface?> _characterFallbacks = new();

    public FontProvider()
    {
        // Nomes iniciados por "@" são variantes verticais, inadequadas para etiquetas.
        _installed = SKFontManager.Default.GetFontFamilies()
            .Where(family => !string.IsNullOrWhiteSpace(family) && family[0] != '@')
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToDictionary(family => family, family => family, StringComparer.OrdinalIgnoreCase);
        Families = [.. _installed.Values.Order(StringComparer.CurrentCultureIgnoreCase)];
    }

    public IReadOnlyList<string> Families { get; }

    public bool IsInstalled(string family) => _installed.ContainsKey(family);

    public string Resolve(string family)
    {
        if (_installed.TryGetValue(family, out var name))
        {
            return name;
        }

        return PreferredFallbacks.FirstOrDefault(_installed.ContainsKey)
            ?? (Families.Count > 0 ? Families[0] : LabelElement.DefaultFontFamily);
    }

    internal ResolvedTypeface GetTypeface(string family, bool isBold, bool isItalic) =>
        _typefaces.GetOrAdd((Resolve(family), isBold, isItalic), key =>
        {
            var typeface = SKFontManager.Default.MatchFamily(key.Family, CreateStyle(key.IsBold, key.IsItalic)) ?? SKTypeface.Default;
            return CreateResolved(typeface, key.IsBold, key.IsItalic);
        });

    /// <summary>Fonte do sistema que possui um caractere ausente na fonte escolhida, ou nulo quando nenhuma possui.</summary>
    internal ResolvedTypeface? GetFallback(int codePoint, bool isBold, bool isItalic) =>
        _characterFallbacks.GetOrAdd((codePoint, isBold, isItalic), key =>
        {
            var typeface = SKFontManager.Default.MatchCharacter(null, CreateStyle(key.IsBold, key.IsItalic), null, key.CodePoint);
            return typeface is null ? null : CreateResolved(typeface, key.IsBold, key.IsItalic);
        });

    private static ResolvedTypeface CreateResolved(SKTypeface typeface, bool isBold, bool isItalic) =>
        new(typeface, isBold && !typeface.IsBold, isItalic && !typeface.IsItalic);

    private static SKFontStyle CreateStyle(bool isBold, bool isItalic) => new(
        isBold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal,
        SKFontStyleWidth.Normal,
        isItalic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
}
