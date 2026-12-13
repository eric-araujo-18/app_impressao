using System.Globalization;
using System.Text;

namespace LabelStudio.Infrastructure.Printers.Common;

/// <summary>Adapta textos às fontes internas das impressoras, que não garantem acentos.</summary>
internal static class AsciiText
{
    /// <summary>Troca letras acentuadas pela letra simples e descarta o que não existe em ASCII.</summary>
    public static string Fold(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var character in text.Normalize(NormalizationForm.FormD))
        {
            if (character is >= ' ' and <= '~')
            {
                result.Append(character);
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                result.Append(character switch
                {
                    '–' or '—' => '-',
                    '“' or '”' => '"',
                    '‘' or '’' => '\'',
                    _ => ' ',
                });
            }
        }

        return result.ToString();
    }
}
