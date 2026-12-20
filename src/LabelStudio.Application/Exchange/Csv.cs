using System.Text;
using LabelStudio.Application.DTOs;

namespace LabelStudio.Application.Exchange;

/// <summary>Arquivo pronto para gravar.</summary>
/// <param name="FileName">Nome sugerido, com a extensão.</param>
/// <param name="Content">Conteúdo.</param>
/// <param name="Rows">Linhas de dados, sem contar o cabeçalho.</param>
public sealed record CsvFile(string FileName, byte[] Content, int Rows)
{
    public const string Extension = ".csv";
}

/// <summary>Planilha a exportar: UTF-8 com marca de ordem, ponto e vírgula e quebras de linha do Windows, como o Excel em português abre direto.</summary>
public sealed class CsvSheet
{
    public const char Separator = ';';

    private readonly StringBuilder _text = new();

    public CsvSheet(IReadOnlyList<string> headers)
    {
        ArgumentNullException.ThrowIfNull(headers);
        Headers = headers;
        Append(headers);
    }

    public IReadOnlyList<string> Headers { get; }

    public int Rows { get; private set; }

    public void Add(params IReadOnlyList<string?> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        if (cells.Count != Headers.Count)
        {
            throw new ArgumentException($"A linha tem {cells.Count} colunas, mas o cabeçalho tem {Headers.Count}.", nameof(cells));
        }

        Append(cells);
        Rows++;
    }

    public CsvFile ToFile(string name) => new(name + CsvFile.Extension, [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(_text.ToString())], Rows);

    /// <summary>
    /// Põe entre aspas o que tem separador, aspas ou quebra de linha. Um texto que começa com =, +, - ou @ ganha um apóstrofo, para que a
    /// planilha não o execute como fórmula; números negativos ficam como estão.
    /// </summary>
    public static string Escape(string? value)
    {
        var text = value ?? string.Empty;
        if (text.Length > 0 && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r' && !IsNegativeNumber(text))
        {
            text = "'" + text;
        }

        return text.IndexOfAny([Separator, '"', '\n', '\r', '\t']) >= 0 ? $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : text;
    }

    /// <summary>Como "-5,00": sinal de menos seguido só de algarismos, vírgula e ponto.</summary>
    private static bool IsNegativeNumber(string text) =>
        text.Length > 1 && text[0] == '-' && text.Skip(1).All(character => char.IsAsciiDigit(character) || character is ',' or '.');

    private void Append(IReadOnlyList<string?> cells)
    {
        for (var index = 0; index < cells.Count; index++)
        {
            if (index > 0)
            {
                _text.Append(Separator);
            }

            _text.Append(Escape(cells[index]));
        }

        _text.Append("\r\n");
    }
}

/// <summary>Uma linha de dados da planilha lida.</summary>
/// <param name="Line">Linha do arquivo em que o registro começa; o cabeçalho é a linha 1.</param>
/// <param name="Cells">Valores, já sem espaços nas pontas.</param>
public sealed record CsvRow(int Line, IReadOnlyList<string> Cells)
{
    /// <summary>Valor da coluna; vazio quando a linha é mais curta que o cabeçalho.</summary>
    public string this[int column] => column >= 0 && column < Cells.Count ? Cells[column] : string.Empty;
}

/// <summary>Planilha lida de um arquivo CSV ou de uma aba do Excel.</summary>
/// <param name="Headers">Nomes das colunas, sem repetição.</param>
/// <param name="Rows">Linhas de dados, sem as vazias.</param>
/// <param name="EncodingName">Codificação reconhecida; "Excel" nas pastas de trabalho.</param>
/// <param name="Separator">Separador reconhecido; nulo nas pastas de trabalho.</param>
public sealed record CsvTable(IReadOnlyList<string> Headers, IReadOnlyList<CsvRow> Rows, string EncodingName, char Separator)
{
    /// <summary>Aba do Excel de onde vieram as linhas; nulo no CSV.</summary>
    public string? Sheet { get; init; }

    /// <summary>Linha do cabeçalho no arquivo: 1 no CSV; no Excel, pode estar abaixo de um título.</summary>
    public int HeaderLine { get; init; } = 1;

    /// <summary>De onde as linhas vieram, para conferir: "UTF-8 · separador ponto e vírgula" ou "aba "Estoque" · cabeçalho na linha 3".</summary>
    public string Description => Sheet is null
        ? $"{EncodingName} · separador {SeparatorName}"
        : $"aba \"{Sheet}\"" + (HeaderLine > 1 ? $" · cabeçalho na linha {HeaderLine}" : string.Empty);

    public string SeparatorName => Separator switch
    {
        ';' => "ponto e vírgula",
        ',' => "vírgula",
        '\t' => "tabulação",
        _ => $"\"{Separator}\"",
    };

    /// <summary>Os primeiros valores preenchidos de uma coluna, para ajudar a reconhecê-la.</summary>
    public string GetSample(int column, int count = 3) => string.Join(
        " · ", Rows.Select(row => row[column]).Where(value => value.Length > 0).Distinct(StringComparer.Ordinal).Take(count));
}

/// <summary>
/// Lê planilhas CSV de qualquer origem comum: UTF-8, com ou sem marca de ordem, UTF-16 e Windows-1252; separadas por ponto e vírgula,
/// vírgula ou tabulação; com valores entre aspas e quebras de linha dentro deles.
/// </summary>
public static class CsvReader
{
    public const int MaxRows = 50_000;

    public const int MaxBytes = 30 * 1024 * 1024;

    private const int WindowsLatin = 1252;

    public static OperationResult<CsvTable> Read(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Length > MaxBytes)
        {
            return Operation.Failure<CsvTable>("csv.size", $"O arquivo passa de {MaxBytes / 1024 / 1024} MB. Divida a planilha em arquivos menores.");
        }

        if (content is [(byte)'P', (byte)'K', ..])
        {
            return Operation.Failure<CsvTable>(
                "csv.workbook",
                "Este arquivo é uma pasta de trabalho do Excel, e não um CSV. No Excel, use \"Salvar como\" e escolha \"CSV UTF-8\" ou \"CSV (separado por vírgulas)\".");
        }

        var (text, encoding) = Decode(content);
        if (text.Contains('\0', StringComparison.Ordinal))
        {
            return Operation.Failure<CsvTable>("csv.binary", "Este arquivo não é uma planilha CSV.");
        }

        // O Excel às vezes indica o separador na primeira linha, como "sep=;".
        char? declared = text.StartsWith("sep=", StringComparison.OrdinalIgnoreCase) && text.Length > 4 && text[4] is not '\r' and not '\n'
            ? text[4]
            : null;
        var separator = declared ?? DetectSeparator(text);
        var records = Parse(text, separator).Skip(declared is null ? 0 : 1).Where(record => record.Cells.Any(cell => cell.Length > 0)).ToList();
        if (records.Count == 0)
        {
            return Operation.Failure<CsvTable>("csv.empty", "O arquivo está vazio.");
        }

        if (records.Count == 1)
        {
            return Operation.Failure<CsvTable>("csv.rows", "O arquivo só tem o cabeçalho, sem nenhuma linha de dados.");
        }

        if (records.Count - 1 > MaxRows)
        {
            return Operation.Failure<CsvTable>("csv.limit", $"A planilha passa de {MaxRows:N0} linhas. Divida em arquivos menores.");
        }

        return Operation.Success(new CsvTable(NameHeaders(records[0].Cells), [.. records.Skip(1)], encoding, separator));
    }

    private static (string Text, string Encoding) Decode(byte[] content)
    {
        if (content is [0xEF, 0xBB, 0xBF, ..])
        {
            return (Encoding.UTF8.GetString(content, 3, content.Length - 3), "UTF-8");
        }

        if (content is [0xFF, 0xFE, ..])
        {
            return (Encoding.Unicode.GetString(content, 2, content.Length - 2), "UTF-16");
        }

        if (content is [0xFE, 0xFF, ..])
        {
            return (Encoding.BigEndianUnicode.GetString(content, 2, content.Length - 2), "UTF-16");
        }

        try
        {
            return (new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(content), "UTF-8");
        }
        catch (DecoderFallbackException)
        {
            // Planilhas gravadas como "CSV (separado por vírgulas)" no Excel em português usam a página de código do Windows.
            return (CodePagesEncodingProvider.Instance.GetEncoding(WindowsLatin)!.GetString(content), "Windows-1252");
        }
    }

    /// <summary>O mais frequente na primeira linha, fora das aspas; no empate, o ponto e vírgula.</summary>
    private static char DetectSeparator(string text)
    {
        int semicolons = 0, commas = 0, tabs = 0;
        var isQuoted = false;
        foreach (var character in text)
        {
            if (character == '"')
            {
                isQuoted = !isQuoted;
            }
            else if (!isQuoted && character is '\n' or '\r')
            {
                break;
            }
            else if (!isQuoted)
            {
                semicolons += character == ';' ? 1 : 0;
                commas += character == ',' ? 1 : 0;
                tabs += character == '\t' ? 1 : 0;
            }
        }

        return semicolons >= commas && semicolons >= tabs ? ';' : tabs >= commas ? '\t' : ',';
    }

    private static List<CsvRow> Parse(string text, char separator)
    {
        var records = new List<CsvRow>();
        var cells = new List<string>();
        var cell = new StringBuilder();
        var (line, start) = (1, 1);
        var (isQuoted, wasQuoted) = (false, false);
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (isQuoted)
            {
                if (character == '"' && index + 1 < text.Length && text[index + 1] == '"')
                {
                    cell.Append('"');
                    index++;
                }
                else if (character == '"')
                {
                    isQuoted = false;
                }
                else
                {
                    line += character == '\n' ? 1 : 0;
                    cell.Append(character);
                }
            }
            else if (character == '"' && cell.Length == 0 && !wasQuoted)
            {
                (isQuoted, wasQuoted) = (true, true);
            }
            else if (character == separator)
            {
                cells.Add(Finish(cell));
                wasQuoted = false;
            }
            else if (character is '\r' or '\n')
            {
                if (character == '\r' && index + 1 < text.Length && text[index + 1] == '\n')
                {
                    index++;
                }

                cells.Add(Finish(cell));
                records.Add(new CsvRow(start, [.. cells]));
                cells.Clear();
                wasQuoted = false;
                start = ++line;
            }
            else
            {
                cell.Append(character);
            }
        }

        if (cell.Length > 0 || cells.Count > 0 || wasQuoted)
        {
            cells.Add(Finish(cell));
            records.Add(new CsvRow(start, [.. cells]));
        }

        return records;
    }

    /// <summary>Tira os espaços das pontas e o apóstrofo que protege fórmulas, posto pela exportação.</summary>
    private static string Finish(StringBuilder cell)
    {
        var value = cell.ToString().Trim();
        cell.Clear();
        return value.Length > 1 && value[0] == '\'' && value[1] is '=' or '+' or '-' or '@' ? value[1..] : value;
    }

    /// <summary>Cabeçalhos sem repetição; os vazios viram "Coluna 3".</summary>
    internal static List<string> NameHeaders(IReadOnlyList<string> cells)
    {
        var headers = new List<string>();
        for (var index = 0; index < cells.Count; index++)
        {
            var name = cells[index].Length > 0 ? cells[index] : $"Coluna {index + 1}";
            var unique = name;
            for (var copy = 2; headers.Contains(unique, StringComparer.OrdinalIgnoreCase); copy++)
            {
                unique = $"{name} ({copy})";
            }

            headers.Add(unique);
        }

        return headers;
    }
}
