using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace LabelStudio.Application.Exchange;

/// <summary>Valores das planilhas no formato que o Excel em português grava e lê: vírgula decimal, datas dd/mm/aaaa, "Sim" e "Não".</summary>
public static partial class CsvValues
{
    private static readonly CultureInfo Brazil = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly string[] DateFormats = ["d/M/yyyy", "d/M/yy", "yyyy-M-d", "d-M-yyyy", "d.M.yyyy"];

    private static readonly HashSet<string> TrueWords = ["sim", "s", "yes", "y", "verdadeiro", "v", "true", "1", "x", "ativo", "ativa"];

    private static readonly HashSet<string> FalseWords = ["nao", "n", "no", "falso", "f", "false", "0", "inativo", "inativa", "desativado", "desativada"];

    public static string Money(decimal? value) => value?.ToString("0.00", Brazil) ?? string.Empty;

    public static string Quantity(decimal? value) => value?.ToString("0.###", Brazil) ?? string.Empty;

    public static string Date(DateOnly? value) => value?.ToString("dd/MM/yyyy", Brazil) ?? string.Empty;

    /// <summary>Data e hora no fuso informado, como "14/12/2026 09:30".</summary>
    public static string DateTime(DateTime utc, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTimeFromUtc(System.DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone).ToString("dd/MM/yyyy HH:mm", Brazil);

    public static string Bool(bool value) => value ? "Sim" : "Não";

    /// <summary>
    /// Lê números como "1.234,56", "1234,56", "R$ 59,90", "-3" e também "59.90". Um único ponto seguido de três algarismos, como em
    /// "1.500", é separador de milhar, como no Brasil.
    /// </summary>
    public static bool TryParseDecimal(string? text, out decimal value)
    {
        value = 0;
        var compact = new StringBuilder();
        foreach (var character in text ?? string.Empty)
        {
            if (!char.IsWhiteSpace(character))
            {
                compact.Append(character);
            }
        }

        var number = compact.ToString();
        var isNegative = number.StartsWith('-');
        number = number.TrimStart('-', '+');
        if (number.StartsWith("R$", StringComparison.OrdinalIgnoreCase))
        {
            number = number[2..];
        }

        if (number.StartsWith('-'))
        {
            isNegative = true;
            number = number[1..];
        }

        if (number.Length == 0 || !number.All(character => char.IsAsciiDigit(character) || character is '.' or ','))
        {
            return false;
        }

        if (ToInvariant(number) is not { } invariant
            || !decimal.TryParse(invariant, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value))
        {
            return false;
        }

        value = isNegative ? -value : value;
        return true;
    }

    /// <summary>Datas como "14/12/2026", "14/12/26" e "2026-12-14"; a hora, quando houver, é ignorada.</summary>
    public static bool TryParseDate(string? text, out DateOnly value)
    {
        var date = (text ?? string.Empty).Trim();
        var end = date.IndexOfAny([' ', 'T']);
        if (end > 0)
        {
            date = date[..end];
        }

        return DateOnly.TryParseExact(date, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);
    }

    /// <summary>"Sim", "Não", "S", "N", "Ativo", "Inativo", "1", "0" e equivalentes, com ou sem acento.</summary>
    public static bool TryParseBool(string? text, out bool value)
    {
        var word = Simplify(text);
        value = TrueWords.Contains(word);
        return value || FalseWords.Contains(word);
    }

    /// <summary>Texto para comparar nomes e cabeçalhos: sem acentos, em minúsculas, com letras e números separados por um espaço.</summary>
    public static string Simplify(string? text)
    {
        var simple = new StringBuilder();
        var isSpace = true;
        foreach (var character in (text ?? string.Empty).Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(character))
            {
                simple.Append(char.ToLowerInvariant(character));
                isSpace = false;
            }
            else if (!isSpace)
            {
                simple.Append(' ');
                isSpace = true;
            }
        }

        return simple.ToString().TrimEnd();
    }

    /// <summary>Verdadeiro para números que o Excel encurtou para notação científica, como "7,89123E+12", perdendo algarismos.</summary>
    public static bool IsScientific(string? text) => ScientificPattern().IsMatch((text ?? string.Empty).Trim());

    /// <summary>Troca o separador decimal por ponto e tira os de milhar; nulo quando a combinação não faz sentido.</summary>
    private static string? ToInvariant(string number)
    {
        var comma = number.LastIndexOf(',');
        var dot = number.LastIndexOf('.');
        if (comma >= 0 && dot >= 0)
        {
            var (decimalMark, groupMark) = comma > dot ? (',', '.') : ('.', ',');
            var position = Math.Max(comma, dot);
            var whole = number[..position];
            return number.Count(character => character == decimalMark) == 1 && IsGrouped(whole, groupMark)
                ? whole.Replace(groupMark.ToString(), string.Empty, StringComparison.Ordinal) + "." + number[(position + 1)..]
                : null;
        }

        if (comma >= 0)
        {
            return number.Count(character => character == ',') == 1 ? number.Replace(',', '.') : null;
        }

        if (dot >= 0 && (number.Count(character => character == '.') > 1 || number.Length - dot - 1 == 3) && IsGrouped(number, '.'))
        {
            return number.Replace(".", string.Empty, StringComparison.Ordinal);
        }

        return number.Count(character => character == '.') <= 1 ? number : null;
    }

    /// <summary>Verdadeiro para "1.234.567": um a três algarismos, sem zero à esquerda, e depois grupos de três.</summary>
    private static bool IsGrouped(string whole, char groupMark)
    {
        var groups = whole.Split(groupMark);
        return groups[0].Length is >= 1 and <= 3
            && (groups[0] != "0" || groups.Length == 1)
            && !(groups[0].Length > 1 && groups[0][0] == '0')
            && groups.Skip(1).All(group => group.Length == 3);
    }

    [GeneratedRegex(@"^\d+([.,]\d+)?[eE]\+\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex ScientificPattern();
}
