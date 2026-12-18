namespace LabelStudio.Domain.Services;

/// <summary>Limpeza dos textos digitados ou colados em cadastros.</summary>
public static class TextCleaner
{
    /// <summary>Remove espaços das pontas e troca quebras de linha e tabulações por espaço.</summary>
    public static string Line(string? value) =>
        string.IsNullOrEmpty(value)
            ? string.Empty
            : string.Concat(value.Select(character => char.IsControl(character) ? ' ' : character)).Trim();

    /// <summary>Mantém as quebras de linha, uniformizadas, em campos de observação.</summary>
    public static string Paragraph(string? value) =>
        string.IsNullOrEmpty(value)
            ? string.Empty
            : string.Concat(value.ReplaceLineEndings("\n").Select(character => char.IsControl(character) && character != '\n' ? ' ' : character)).Trim();

    public static string Digits(string? value) =>
        string.IsNullOrEmpty(value) ? string.Empty : string.Concat(value.Where(char.IsAsciiDigit));
}
