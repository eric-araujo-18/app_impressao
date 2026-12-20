using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using LabelStudio.Application.DTOs;

namespace LabelStudio.Application.Exchange;

/// <summary>Pasta de trabalho do Excel pronta para gravar.</summary>
/// <param name="FileName">Nome sugerido, com a extensão.</param>
/// <param name="Content">Conteúdo.</param>
/// <param name="Rows">Linhas de dados, sem contar o cabeçalho.</param>
public sealed record XlsxFile(string FileName, byte[] Content, int Rows)
{
    public const string Extension = ".xlsx";

    /// <summary>Pasta de trabalho do Excel com macros, que guarda as planilhas do mesmo jeito.</summary>
    public const string MacroExtension = ".xlsm";
}

/// <summary>Lê a planilha a importar, do Excel ou CSV, pelo conteúdo do arquivo, e não pela extensão.</summary>
public static class SpreadsheetReader
{
    /// <param name="content">Bytes do arquivo.</param>
    /// <param name="score">
    /// Quantas células de uma linha são cabeçalhos conhecidos. Nas pastas do Excel, escolhe a aba e a linha do cabeçalho; sem ela, vale a
    /// primeira linha preenchida da primeira aba.
    /// </param>
    public static OperationResult<CsvTable> Read(byte[] content, Func<IReadOnlyList<string>, int>? score = null)
    {
        ArgumentNullException.ThrowIfNull(content);

        // Arquivo composto do Office: o .xls antigo, ou um .xlsx protegido por senha, que o Excel guarda cifrado nesse formato.
        if (content is [0xD0, 0xCF, 0x11, 0xE0, ..])
        {
            return Operation.Failure<CsvTable>(
                "xlsx.legacy",
                "Esta planilha é do Excel antigo (.xls) ou está protegida por senha. Abra-a no Excel, tire a senha se houver, use \"Salvar como\" e escolha \"Pasta de Trabalho do Excel (.xlsx)\".");
        }

        return content is [(byte)'P', (byte)'K', ..] ? XlsxReader.Read(content, score) : CsvReader.Read(content);
    }
}

/// <summary>
/// Lê pastas de trabalho do Excel (.xlsx e .xlsm) sem precisar do Excel instalado. Os valores chegam como texto no formato brasileiro, como
/// se tivessem sido digitados: 59,9 nos números, 25/03/1990 nas datas e Sim ou Não em verdadeiro e falso. Daí em diante, a importação é a
/// mesma das planilhas CSV. Fórmulas valem pelo último resultado que o Excel gravou.
/// </summary>
public static class XlsxReader
{
    /// <summary>Linhas preenchidas, do alto de cada aba, em que o cabeçalho é procurado: planilhas feitas à mão costumam ter um título em cima.</summary>
    public const int HeaderSearchRows = 10;

    private const int MaxColumns = 16_384;

    private const long MaxPartBytes = 512L * 1024 * 1024;

    private const string Unreadable =
        "Não foi possível ler esta planilha do Excel. Abra-a no Excel, use \"Salvar como\" e escolha \"Pasta de Trabalho do Excel (.xlsx)\".";

    private static readonly CultureInfo Brazil = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly XmlReaderSettings Settings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
    };

    public static OperationResult<CsvTable> Read(byte[] content, Func<IReadOnlyList<string>, int>? score = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Length > CsvReader.MaxBytes)
        {
            return Operation.Failure<CsvTable>("csv.size", $"O arquivo passa de {CsvReader.MaxBytes / 1024 / 1024} MB. Divida a planilha em arquivos menores.");
        }

        try
        {
            using var archive = new ZipArchive(new MemoryStream(content, writable: false), ZipArchiveMode.Read);
            return Read(archive, score ?? (_ => 0));
        }
        catch (Exception exception) when (exception is InvalidDataException or XmlException or IOException or NotSupportedException)
        {
            return Operation.Failure<CsvTable>("xlsx.invalid", Unreadable);
        }
    }

    private static OperationResult<CsvTable> Read(ZipArchive archive, Func<IReadOnlyList<string>, int> score)
    {
        if (Find(archive, "mimetype") is not null || Find(archive, "content.xml") is not null)
        {
            return Operation.Failure<CsvTable>(
                "xlsx.ods", "Planilhas do LibreOffice (.ods) não são lidas. No LibreOffice, use \"Salvar como\" e escolha \"Excel 2007-365 (.xlsx)\".");
        }

        var workbookPath = ReadRelations(archive, string.Empty).Values
            .Where(relation => relation.Type.EndsWith("/officeDocument", StringComparison.Ordinal))
            .Select(relation => relation.Target)
            .FirstOrDefault() ?? "xl/workbook.xml";
        if (workbookPath.EndsWith(".bin", StringComparison.OrdinalIgnoreCase))
        {
            return Operation.Failure<CsvTable>(
                "xlsx.binary", "Esta é uma pasta de trabalho binária do Excel (.xlsb). No Excel, use \"Salvar como\" e escolha \"Pasta de Trabalho do Excel (.xlsx)\".");
        }

        if (Find(archive, workbookPath) is not { } workbookEntry || ReadWorkbook(workbookEntry) is not { } workbook)
        {
            return Operation.Failure<CsvTable>("xlsx.invalid", "Este arquivo não é uma planilha do Excel nem CSV.");
        }

        var relations = ReadRelations(archive, workbookPath);
        var context = new SheetContext(
            Part(archive, relations, "/sharedStrings") is { } strings ? ReadStrings(strings) : [],
            Part(archive, relations, "/styles") is { } styles ? ReadStyles(styles) : [],
            workbook.Date1904);

        // As abas visíveis primeiro, na ordem das guias; as escondidas só ficam como reserva.
        var sheets = workbook.Sheets
            .Select(sheet => (sheet.Name, sheet.IsVisible, Entry: relations.TryGetValue(sheet.Relation, out var relation)
                && relation.Type.EndsWith("/worksheet", StringComparison.Ordinal) ? Find(archive, relation.Target) : null))
            .Where(sheet => sheet.Entry is not null)
            .OrderBy(sheet => sheet.IsVisible ? 0 : 1)
            .ToList();

        // O cabeçalho é a linha com mais colunas reconhecidas, em qualquer aba; no empate, a primeira.
        (int Sheet, int Row, int Score)? best = null;
        int? firstFilled = null;
        for (var index = 0; index < sheets.Count; index++)
        {
            var top = ReadRows(sheets[index].Entry!, context, HeaderSearchRows);
            firstFilled ??= top.Count > 0 ? index : null;
            for (var row = 0; row < top.Count; row++)
            {
                var points = score(top[row].Cells);
                if (points > (best?.Score ?? 0))
                {
                    best = (index, row, points);
                }
            }
        }

        if (best is null && firstFilled is null)
        {
            return Operation.Failure<CsvTable>("csv.empty", "A planilha está vazia.");
        }

        var (chosen, header) = best is { } found ? (found.Sheet, found.Row) : (firstFilled!.Value, 0);
        var rows = ReadRows(sheets[chosen].Entry!, context, header + CsvReader.MaxRows + 2);
        var name = sheets[chosen].Name;
        if (rows.Count - header - 1 > CsvReader.MaxRows)
        {
            return Operation.Failure<CsvTable>("csv.limit", $"A aba \"{name}\" passa de {CsvReader.MaxRows:N0} linhas. Divida em arquivos menores.");
        }

        if (rows.Count - header - 1 == 0)
        {
            return Operation.Failure<CsvTable>("csv.rows", $"A aba \"{name}\" só tem o cabeçalho, sem nenhuma linha de dados.");
        }

        return Operation.Success(
            new CsvTable(CsvReader.NameHeaders(rows[header].Cells), [.. rows.Skip(header + 1)], "Excel", '\0') { Sheet = name, HeaderLine = rows[header].Line });
    }

    /// <summary>Linhas com algum valor, até o limite, com o número da linha no Excel e sem as células vazias do fim.</summary>
    private static List<CsvRow> ReadRows(ZipArchiveEntry entry, SheetContext context, int limit)
    {
        var rows = new List<CsvRow>();
        using var stream = Open(entry);
        using var reader = XmlReader.Create(stream, Settings);
        var line = 0;
        while (rows.Count < limit && reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "row")
            {
                continue;
            }

            line = int.TryParse(reader.GetAttribute("r"), NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 ? number : line + 1;
            var cells = ReadRow(reader, context);
            var count = cells.FindLastIndex(cell => cell.Length > 0) + 1;
            if (count > 0)
            {
                rows.Add(new CsvRow(line, cells[..count]));
            }
        }

        return rows;
    }

    /// <summary>Células da linha, cada uma na sua coluna: o Excel não grava as vazias.</summary>
    private static List<string> ReadRow(XmlReader reader, SheetContext context)
    {
        var cells = new List<string>();
        if (reader.IsEmptyElement)
        {
            return cells;
        }

        var depth = reader.Depth;
        var column = -1;
        reader.Read();
        while (reader.Depth > depth)
        {
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "c")
            {
                reader.Read();
                continue;
            }

            column = ColumnOf(reader.GetAttribute("r")) ?? column + 1;
            var value = ReadCell(reader, context);
            if (value.Length > 0 && column < MaxColumns)
            {
                while (cells.Count <= column)
                {
                    cells.Add(string.Empty);
                }

                cells[column] = value;
            }
        }

        return cells;
    }

    private static string ReadCell(XmlReader reader, SheetContext context)
    {
        var type = reader.GetAttribute("t");
        var style = int.TryParse(reader.GetAttribute("s"), NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < context.Styles.Count
            ? context.Styles[index]
            : default;
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return string.Empty;
        }

        string? raw = null;
        string? inline = null;
        var depth = reader.Depth;
        reader.Read();
        while (reader.Depth > depth)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "v")
            {
                raw = reader.ReadElementContentAsString();
            }
            else if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "is")
            {
                inline = ReadRichText(reader);
            }
            else if (reader.NodeType == XmlNodeType.Element)
            {
                reader.Skip();
            }
            else
            {
                reader.Read();
            }
        }

        reader.Read();
        return ToText(type, raw, inline, style, context).Trim();
    }

    private static string ToText(string? type, string? raw, string? inline, NumberStyle style, SheetContext context) => type switch
    {
        "s" => int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < context.Strings.Count ? context.Strings[index] : string.Empty,
        "inlineStr" => inline ?? raw ?? string.Empty,
        "str" or "e" => raw ?? string.Empty,
        "b" => raw switch { "1" or "true" => "Sim", "0" or "false" => "Não", _ => string.Empty },
        "d" => DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var moment) ? FormatMoment(moment, isTimeOnly: false) : raw ?? string.Empty,
        _ => FormatNumber(raw ?? inline ?? string.Empty, style, context.Date1904),
    };

    private static string FormatNumber(string raw, NumberStyle style, bool date1904)
    {
        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
        {
            return raw;
        }

        if (style.IsDate && number is >= 0 and < 2_958_466)
        {
            var serial = number + (date1904 ? 1462 : 0);
            return FormatMoment(DateTime.FromOADate(serial), isTimeOnly: serial < 1);
        }

        // Quinze algarismos, como o Excel mostra: 24,499999999999996 é 24,5.
        if (!decimal.TryParse(number.ToString("G15", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return raw;
        }

        // Um código com zeros à esquerda guardado como número, no formato "0000000000000", volta com os zeros.
        // As casas do formato valem como mínimo, nunca para arredondar: 160 em "#,##0.00" é 160,00, e 2,125 continua 2,125.
        return style.Digits > 0 && value >= 0 && value == decimal.Truncate(value)
            ? value.ToString(new string('0', style.Digits), CultureInfo.InvariantCulture)
            : value.ToString((style.Decimals > 0 ? "0." + new string('0', style.Decimals) : "0.") + "###############", Brazil);
    }

    private static string FormatMoment(DateTime moment, bool isTimeOnly)
    {
        var rounded = new DateTime((moment.Ticks + (TimeSpan.TicksPerSecond / 2)) / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, DateTimeKind.Unspecified);
        var time = rounded.TimeOfDay;
        var clock = time.Seconds == 0 ? "HH:mm" : "HH:mm:ss";
        var format = isTimeOnly ? clock : time == TimeSpan.Zero ? "dd/MM/yyyy" : "dd/MM/yyyy " + clock;
        return rounded.ToString(format, CultureInfo.InvariantCulture);
    }

    /// <summary>"AB12" é a coluna 27, contada a partir de zero; nulo sem a referência.</summary>
    private static int? ColumnOf(string? reference)
    {
        var (column, letters) = (0, 0);
        foreach (var character in reference ?? string.Empty)
        {
            if (!char.IsAsciiLetter(character) || ++letters > 3)
            {
                break;
            }

            column = (column * 26) + (char.ToUpperInvariant(character) - 'A' + 1);
        }

        return letters is > 0 and <= 3 ? column - 1 : null;
    }

    /// <summary>Texto de uma célula ou de um texto compartilhado, juntando os trechos formatados e sem a leitura fonética.</summary>
    private static string ReadRichText(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return string.Empty;
        }

        var text = new StringBuilder();
        var depth = reader.Depth;
        reader.Read();
        while (reader.Depth > depth)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "t")
            {
                text.Append(reader.ReadElementContentAsString());
            }
            else if (reader.NodeType == XmlNodeType.Element && reader.LocalName is "rPh" or "phoneticPr")
            {
                reader.Skip();
            }
            else
            {
                reader.Read();
            }
        }

        reader.Read();
        return text.ToString();
    }

    private static List<string> ReadStrings(ZipArchiveEntry entry)
    {
        var strings = new List<string>();
        using var stream = Open(entry);
        using var reader = XmlReader.Create(stream, Settings);
        reader.MoveToContent();
        while (!reader.EOF)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "si")
            {
                strings.Add(ReadRichText(reader));
            }
            else
            {
                reader.Read();
            }
        }

        return strings;
    }

    /// <summary>Para cada estilo de célula, se o número é uma data ou um código com zeros à esquerda.</summary>
    private static List<NumberStyle> ReadStyles(ZipArchiveEntry entry)
    {
        var formats = new Dictionary<int, string>();
        var styles = new List<int>();
        var isCellStyle = false;
        using var stream = Open(entry);
        using var reader = XmlReader.Create(stream, Settings);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.LocalName == "cellXfs")
            {
                isCellStyle = false;
            }
            else if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "numFmt" && FormatId(reader) is { } id)
            {
                formats[id] = reader.GetAttribute("formatCode") ?? string.Empty;
            }
            else if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "cellXfs")
            {
                isCellStyle = !reader.IsEmptyElement;
            }
            else if (isCellStyle && reader.NodeType == XmlNodeType.Element && reader.LocalName == "xf")
            {
                styles.Add(FormatId(reader) ?? 0);
            }
        }

        return [.. styles.Select(id => formats.TryGetValue(id, out var code) ? NumberStyle.FromCode(code) : NumberStyle.BuiltIn(id))];
    }

    private static int? FormatId(XmlReader reader) =>
        int.TryParse(reader.GetAttribute("numFmtId"), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;

    private static Workbook? ReadWorkbook(ZipArchiveEntry entry)
    {
        using var stream = Open(entry);
        using var reader = XmlReader.Create(stream, Settings);
        if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "workbook")
        {
            return null;
        }

        var (date1904, sheets) = (false, new List<WorkbookSheet>());
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "workbookPr")
            {
                date1904 = reader.GetAttribute("date1904") is "1" or "true";
            }
            else if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "sheet")
            {
                var (name, state) = (reader.GetAttribute("name") ?? string.Empty, reader.GetAttribute("state"));
                sheets.Add(new WorkbookSheet(name, RelationId(reader), state is null or "visible"));
            }
        }

        return new Workbook(date1904, sheets);
    }

    /// <summary>O atributo r:id, no espaço de nomes das relações, seja o do Excel comum, seja o do formato estrito.</summary>
    private static string RelationId(XmlReader reader)
    {
        var id = string.Empty;
        for (var more = reader.MoveToFirstAttribute(); more; more = reader.MoveToNextAttribute())
        {
            if (reader.LocalName == "id" && reader.NamespaceURI.Contains("relationships", StringComparison.Ordinal))
            {
                id = reader.Value;
            }
        }

        reader.MoveToElement();
        return id;
    }

    /// <summary>Relações de uma parte do pacote, com o caminho de cada destino já resolvido; a parte vazia é o próprio pacote.</summary>
    private static Dictionary<string, (string Target, string Type)> ReadRelations(ZipArchive archive, string part)
    {
        var folder = part[..(part.LastIndexOf('/') + 1)];
        var relations = new Dictionary<string, (string Target, string Type)>(StringComparer.Ordinal);
        if (Find(archive, $"{folder}_rels/{part[folder.Length..]}.rels") is not { } entry)
        {
            return relations;
        }

        using var stream = Open(entry);
        using var reader = XmlReader.Create(stream, Settings);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "Relationship" && reader.GetAttribute("TargetMode") != "External"
                && reader.GetAttribute("Id") is { } id && reader.GetAttribute("Target") is { } target)
            {
                relations[id] = (Resolve(folder, target), reader.GetAttribute("Type") ?? string.Empty);
            }
        }

        return relations;
    }

    private static ZipArchiveEntry? Part(ZipArchive archive, Dictionary<string, (string Target, string Type)> relations, string type) =>
        relations.Values.Where(relation => relation.Type.EndsWith(type, StringComparison.Ordinal)).Select(relation => Find(archive, relation.Target))
            .FirstOrDefault(entry => entry is not null);

    private static string Resolve(string folder, string target)
    {
        var parts = new List<string>();
        foreach (var part in (target.StartsWith('/') ? target[1..] : folder + target).Split('/'))
        {
            if (part == "..")
            {
                if (parts.Count > 0)
                {
                    parts.RemoveAt(parts.Count - 1);
                }
            }
            else if (part is not "." and not "")
            {
                parts.Add(Uri.UnescapeDataString(part));
            }
        }

        return string.Join('/', parts);
    }

    private static ZipArchiveEntry? Find(ZipArchive archive, string path) =>
        archive.GetEntry(path) ?? archive.Entries.FirstOrDefault(entry => string.Equals(entry.FullName.TrimStart('/'), path, StringComparison.OrdinalIgnoreCase));

    private static LimitedStream Open(ZipArchiveEntry entry) => new(entry.Open(), MaxPartBytes);

    private sealed record Workbook(bool Date1904, IReadOnlyList<WorkbookSheet> Sheets);

    private sealed record WorkbookSheet(string Name, string Relation, bool IsVisible);

    private sealed record SheetContext(IReadOnlyList<string> Strings, IReadOnlyList<NumberStyle> Styles, bool Date1904);

    /// <summary>O que o formato de número de uma célula diz sobre o valor.</summary>
    /// <param name="IsDate">O número é uma data ou uma hora.</param>
    /// <param name="Digits">Algarismos de um formato só de zeros, como "0000000000000"; zero nos outros.</param>
    /// <param name="Decimals">Casas decimais que o formato sempre mostra, como as duas de "#,##0.00".</param>
    private readonly record struct NumberStyle(bool IsDate, int Digits, int Decimals = 0)
    {
        /// <summary>Formatos já embutidos no Excel, que não aparecem no arquivo: as datas e os números com duas casas.</summary>
        public static NumberStyle BuiltIn(int id) => new(
            id is (>= 14 and <= 22) or (>= 27 and <= 36) or (>= 45 and <= 47) or (>= 50 and <= 58), 0, id is 2 or 4 or 8 or 10 or 40 or 44 ? 2 : 0);

        /// <summary>Lê a primeira seção do formato, sem os textos entre aspas, os caracteres escapados, as cores e a moeda.</summary>
        public static NumberStyle FromCode(string code)
        {
            var section = new StringBuilder();
            var isElapsed = false;
            for (var index = 0; index < code.Length && code[index] != ';'; index++)
            {
                switch (code[index])
                {
                    case '"':
                        var close = code.IndexOf('"', index + 1);
                        index = close < 0 ? code.Length : close;
                        break;
                    case '\\' or '_' or '*':
                        index++;
                        break;
                    case '[':
                        var end = code.IndexOf(']', index + 1);
                        var inside = end < 0 ? string.Empty : code[(index + 1)..end];
                        isElapsed |= inside.Length > 0 && inside.All(character => char.ToLowerInvariant(character) is 'h' or 'm' or 's');
                        index = end < 0 ? code.Length : end;
                        break;
                    default:
                        section.Append(char.ToLowerInvariant(code[index]));
                        break;
                }
            }

            var text = section.ToString();
            var isDate = isElapsed || (text != "general" && text.IndexOfAny(['d', 'm', 'y', 'h', 's']) >= 0);
            var point = text.IndexOf('.', StringComparison.Ordinal);
            var decimals = isDate || point < 0 ? 0 : text[(point + 1)..].TakeWhile(character => character == '0').Count();
            return new(isDate, !isDate && text.Length > 1 && text.All(character => character == '0') ? text.Length : 0, decimals);
        }
    }

    /// <summary>Recusa uma parte que, descompactada, passe do limite: um arquivo pequeno não pode encher a memória.</summary>
    private sealed class LimitedStream(Stream inner, long limit) : Stream
    {
        private long _read;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => _read;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));

        public override int Read(Span<byte> buffer) => Count(inner.Read(buffer));

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }

        private int Count(int read)
        {
            _read += read;
            return _read > limit ? throw new InvalidDataException("A planilha descompactada é grande demais.") : read;
        }
    }
}

/// <summary>
/// Pasta de trabalho do Excel com uma aba: cabeçalho em negrito e fixo no alto, e as colunas de códigos formatadas como texto, para que o
/// Excel não tire os zeros à esquerda do que for digitado nelas. Nas outras, 59,90 entra como número com duas casas e 14/12/2026 como data,
/// para somar e filtrar no Excel; códigos com zero à esquerda ou com mais de 11 algarismos, como os de barras, ficam como texto.
/// </summary>
public sealed partial class XlsxSheet
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string ContentTypes = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>
        """;

    private const string PackageRelations = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>
        """;

    private const string WorkbookRelations = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>
        """;

    /// <summary>Estilos: 0 comum, 1 cabeçalho em negrito, 2 texto, 3 número com duas casas, 4 data, 5 data e hora.</summary>
    private const string Styles = """
        <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
        <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><numFmts count="2"><numFmt numFmtId="164" formatCode="dd/mm/yyyy"/><numFmt numFmtId="165" formatCode="dd/mm/yyyy hh:mm"/></numFmts><fonts count="2"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font><font><b/><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="6"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/><xf numFmtId="49" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="4" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="165" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>
        """;

    private readonly List<IReadOnlyList<string?>> _rows = [];

    private readonly HashSet<int> _textColumns;

    /// <summary>Maior texto que uma célula do Excel guarda.</summary>
    private const int MaxCellText = 32_767;

    private string _title = "Planilha";

    /// <param name="title">Nome da aba.</param>
    /// <param name="headers">Cabeçalhos, na primeira linha.</param>
    /// <param name="textColumns">Colunas, a partir de zero, guardadas sempre como texto.</param>
    public XlsxSheet(string title, IReadOnlyList<string> headers, IEnumerable<int>? textColumns = null)
        : this(headers, textColumns)
    {
        Title = title;
    }

    /// <param name="headers">Cabeçalhos, na primeira linha.</param>
    /// <param name="textColumns">Colunas, a partir de zero, guardadas sempre como texto.</param>
    public XlsxSheet(IReadOnlyList<string> headers, IEnumerable<int>? textColumns = null)
    {
        ArgumentNullException.ThrowIfNull(headers);
        Headers = headers;
        _textColumns = [.. textColumns ?? []];
    }

    /// <summary>Nome da aba, sem os caracteres que o Excel não aceita e com no máximo 31 deles.</summary>
    public string Title
    {
        get => _title;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            var name = string.Concat(value.Where(character => character is not (':' or '\\' or '/' or '?' or '*' or '[' or ']'))).Trim('\'', ' ');
            _title = name.Length == 0 ? "Planilha" : name[..Math.Min(name.Length, 31)];
        }
    }

    public IReadOnlyList<string> Headers { get; }

    public int Rows => _rows.Count;

    public void Add(params IReadOnlyList<string?> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        if (cells.Count != Headers.Count)
        {
            throw new ArgumentException($"A linha tem {cells.Count} colunas, mas o cabeçalho tem {Headers.Count}.", nameof(cells));
        }

        _rows.Add(cells);
    }

    public XlsxFile ToFile(string name)
    {
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(archive, "[Content_Types].xml", ContentTypes);
            Write(archive, "_rels/.rels", PackageRelations);
            Write(archive, "xl/_rels/workbook.xml.rels", WorkbookRelations);
            Write(archive, "xl/styles.xml", Styles);
            Write(archive, "xl/workbook.xml", WriteWorkbook);
            Write(archive, "xl/worksheets/sheet1.xml", WriteSheet);
        }

        return new XlsxFile(name + XlsxFile.Extension, memory.ToArray(), Rows);
    }

    /// <summary>Nome da coluna no Excel: 0 é A, 26 é AA.</summary>
    public static string ColumnName(int column)
    {
        var name = string.Empty;
        for (var number = column + 1; number > 0; number = (number - 1) / 26)
        {
            name = (char)('A' + ((number - 1) % 26)) + name;
        }

        return name;
    }

    private static void Write(ZipArchive archive, string path, string text)
    {
        using var stream = archive.CreateEntry(path, CompressionLevel.Optimal).Open();
        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        writer.Write(text.Trim());
    }

    private static void Write(ZipArchive archive, string path, Action<XmlWriter> write)
    {
        using var stream = archive.CreateEntry(path, CompressionLevel.Optimal).Open();
        using var xml = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
        write(xml);
    }

    /// <summary>Tira os caracteres de controle, que o XML não aceita, e o que passa do tamanho de uma célula.</summary>
    private static string Clean(string text)
    {
        var clean = text.All(XmlConvert.IsXmlChar) ? text : string.Concat(text.Where(character => XmlConvert.IsXmlChar(character) || char.IsSurrogate(character)));
        return clean.Length > MaxCellText ? clean[..MaxCellText] : clean;
    }

    /// <summary>"59,90", "-5", "0,250" e "1500"; não "0789", que é código, nem números com mais de 11 algarismos, como os códigos de barras.</summary>
    [GeneratedRegex(@"^-?(0|[1-9]\d{0,10})(,\d{1,10})?$", RegexOptions.CultureInvariant)]
    private static partial Regex BrazilianNumber();

    /// <summary>"14/12/2026" e "14/12/2026 09:30", como as planilhas gravam datas.</summary>
    [GeneratedRegex(@"^\d{2}/\d{2}/\d{4}( \d{2}:\d{2})?$", RegexOptions.CultureInvariant)]
    private static partial Regex BrazilianDate();

    /// <summary>Número e estilo que a célula recebe; nulo quando ela fica como texto.</summary>
    private static (string Value, string? Style)? ToNumber(string value)
    {
        if (BrazilianNumber().IsMatch(value))
        {
            // Com duas casas, como os valores em reais, o Excel mostra sempre as duas.
            var comma = value.IndexOf(',', StringComparison.Ordinal);
            return (value.Replace(',', '.'), comma >= 0 && value.Length - comma - 1 == 2 ? "3" : null);
        }

        if (BrazilianDate().IsMatch(value)
            && DateTime.TryParseExact(value, ["dd/MM/yyyy", "dd/MM/yyyy HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var moment)
            && moment.Year >= 1900)
        {
            return (moment.ToOADate().ToString("R", CultureInfo.InvariantCulture), value.Length > 10 ? "5" : "4");
        }

        return null;
    }

    private void WriteWorkbook(XmlWriter xml)
    {
        xml.WriteStartDocument(standalone: true);
        xml.WriteStartElement("workbook", Main);
        xml.WriteAttributeString("xmlns", "r", null, Relationships);
        xml.WriteStartElement("sheets", Main);
        xml.WriteStartElement("sheet", Main);
        xml.WriteAttributeString("name", Clean(Title));
        xml.WriteAttributeString("sheetId", "1");
        xml.WriteAttributeString("id", Relationships, "rId1");
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private void WriteSheet(XmlWriter xml)
    {
        xml.WriteStartDocument(standalone: true);
        xml.WriteStartElement("worksheet", Main);

        // O cabeçalho fica à vista enquanto a lista rola.
        xml.WriteStartElement("sheetViews", Main);
        xml.WriteStartElement("sheetView", Main);
        xml.WriteAttributeString("workbookViewId", "0");
        xml.WriteStartElement("pane", Main);
        xml.WriteAttributeString("ySplit", "1");
        xml.WriteAttributeString("topLeftCell", "A2");
        xml.WriteAttributeString("activePane", "bottomLeft");
        xml.WriteAttributeString("state", "frozen");
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();

        xml.WriteStartElement("cols", Main);
        for (var column = 0; column < Headers.Count; column++)
        {
            var longest = _rows.Select(row => row[column]?.Length ?? 0).Prepend(Headers[column].Length).Max();
            xml.WriteStartElement("col", Main);
            xml.WriteAttributeString("min", (column + 1).ToString(CultureInfo.InvariantCulture));
            xml.WriteAttributeString("max", (column + 1).ToString(CultureInfo.InvariantCulture));
            xml.WriteAttributeString("width", Math.Clamp(longest + 3, 10, 60).ToString(CultureInfo.InvariantCulture));
            xml.WriteAttributeString("customWidth", "1");
            if (_textColumns.Contains(column))
            {
                xml.WriteAttributeString("style", "2");
            }

            xml.WriteEndElement();
        }

        xml.WriteEndElement();

        xml.WriteStartElement("sheetData", Main);
        WriteRow(xml, 1, Headers, isHeader: true);
        for (var index = 0; index < _rows.Count; index++)
        {
            WriteRow(xml, index + 2, _rows[index], isHeader: false);
        }

        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private void WriteRow(XmlWriter xml, int line, IReadOnlyList<string?> cells, bool isHeader)
    {
        var number = line.ToString(CultureInfo.InvariantCulture);
        xml.WriteStartElement("row", Main);
        xml.WriteAttributeString("r", number);
        for (var column = 0; column < cells.Count; column++)
        {
            if (cells[column] is not { Length: > 0 } value)
            {
                continue;
            }

            xml.WriteStartElement("c", Main);
            xml.WriteAttributeString("r", ColumnName(column) + number);
            var isText = _textColumns.Contains(column);
            if (!isHeader && !isText && ToNumber(value) is var (cellValue, style))
            {
                if (style is not null)
                {
                    xml.WriteAttributeString("s", style);
                }

                xml.WriteElementString("v", Main, cellValue);
            }
            else
            {
                xml.WriteAttributeString("t", "inlineStr");
                if (isHeader || isText)
                {
                    xml.WriteAttributeString("s", isHeader ? "1" : "2");
                }

                xml.WriteStartElement("is", Main);
                xml.WriteElementString("t", Main, Clean(value));
                xml.WriteEndElement();
            }

            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }
}
