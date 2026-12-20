using System.Globalization;
using System.IO.Compression;
using System.Text;
using LabelStudio.Application.Exchange;

namespace StockManager.UnitTests;

/// <summary>Pastas de trabalho do Excel: o modelo gravado, a leitura de planilhas feitas à mão e os arquivos que não dá para ler.</summary>
public sealed class XlsxTests
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string Relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string PackageRelations = "http://schemas.openxmlformats.org/package/2006/relationships";

    private static readonly string Today = new DateTime(2026, 12, 14).ToOADate().ToString(CultureInfo.InvariantCulture);

    [Fact]
    public void Modelo_gravado_volta_igual_pela_leitura()
    {
        var sheet = new XlsxSheet("Produtos: [modelo]", ["Código de barras", "Nome", "Preço", "Estoque", "Início"], textColumns: [0]);
        sheet.Add("0789123456781", "Camiseta \"básica\" & cia", "59,90", "10", "01/12/2026");
        sheet.Add(null, "Cinto", "-5,5", string.Empty, null);
        var file = sheet.ToFile("Modelo de produtos");
        Assert.Equal(("Modelo de produtos.xlsx", 2, "Produtos modelo"), (file.FileName, file.Rows, sheet.Title));

        // O código fica como texto, para manter o zero; o preço é número, com duas casas; o cabeçalho fica fixo.
        var xml = Part(file.Content, "xl/worksheets/sheet1.xml");
        Assert.Contains("state=\"frozen\"", xml, StringComparison.Ordinal);
        Assert.Contains("<col min=\"1\" max=\"1\" width=\"19\" customWidth=\"1\" style=\"2\" />", xml, StringComparison.Ordinal);
        Assert.Contains("<c r=\"C2\" s=\"3\"><v>59.90</v></c>", xml, StringComparison.Ordinal);
        Assert.Contains("<c r=\"D2\"><v>10</v></c>", xml, StringComparison.Ordinal);

        var table = Read(file.Content);
        Assert.Equal(["Código de barras", "Nome", "Preço", "Estoque", "Início"], table.Headers);
        Assert.Equal(["0789123456781", "Camiseta \"básica\" & cia", "59,90", "10", "01/12/2026"], table.Rows[0].Cells);
        Assert.Equal([string.Empty, "Cinto", "-5,5"], table.Rows[1].Cells);
        Assert.Equal((2, 3), (table.Rows[0].Line, table.Rows[1].Line));
        Assert.Equal("aba \"Produtos modelo\"", table.Description);
        Assert.Equal(["A", "Z", "AA", "AZ", "BA", "XFD"], new[] { 0, 25, 26, 51, 52, 16_383 }.Select(XlsxSheet.ColumnName));
    }

    [Fact]
    public void Exportacao_grava_valores_e_datas_que_o_Excel_soma_e_codigos_como_texto()
    {
        var sheet = new XlsxSheet(["Venda", "Data", "Código de barras", "Total", "Peso", "Quantidade", "Observação"]) { Title = "Vendas" };
        sheet.Add("000123", "14/12/2026 09:30", "7891234567895", "1500,00", "0,250", "-2", "=SOMA(A1:A9)");
        var file = sheet.ToFile("Vendas 2026-12-14");
        Assert.Equal("Vendas 2026-12-14.xlsx", file.FileName);
        Assert.Contains("name=\"Vendas\"", Part(file.Content, "xl/workbook.xml"), StringComparison.Ordinal);

        // A venda e o código de barras ficam como texto; a data é data, o total tem duas casas, e nada vira fórmula.
        var xml = Part(file.Content, "xl/worksheets/sheet1.xml");
        var moment = new DateTime(2026, 12, 14, 9, 30, 0).ToOADate().ToString("R", CultureInfo.InvariantCulture);
        Assert.Contains("<c r=\"A2\" t=\"inlineStr\"><is><t>000123</t></is></c>", xml, StringComparison.Ordinal);
        Assert.Contains($"<c r=\"B2\" s=\"5\"><v>{moment}</v></c>", xml, StringComparison.Ordinal);
        Assert.Contains("<c r=\"C2\" t=\"inlineStr\"><is><t>7891234567895</t></is></c>", xml, StringComparison.Ordinal);
        Assert.Contains("<c r=\"D2\" s=\"3\"><v>1500.00</v></c>", xml, StringComparison.Ordinal);
        Assert.Contains("<c r=\"E2\"><v>0.250</v></c>", xml, StringComparison.Ordinal);
        Assert.Contains("<c r=\"F2\"><v>-2</v></c>", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("<f>", xml, StringComparison.Ordinal);

        Assert.Equal(["000123", "14/12/2026 09:30", "7891234567895", "1500,00", "0,25", "-2", "=SOMA(A1:A9)"], Read(file.Content).Rows[0].Cells);
    }

    [Fact]
    public void Planilha_feita_a_mao_tem_o_cabecalho_procurado_abaixo_do_titulo_e_na_aba_certa()
    {
        var content = Package(
            ("_rels/.rels", Rels(("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", $"""
                <workbook xmlns="{Main}" xmlns:r="{Relations}"><sheets>
                <sheet name="Capa" sheetId="1" r:id="rId1"/><sheet name="Antiga" sheetId="2" state="hidden" r:id="rId2"/><sheet name="Estoque" sheetId="3" r:id="rId3"/>
                </sheets></workbook>
                """),
            ("xl/_rels/workbook.xml.rels", Rels(
                ("rId1", "worksheet", "worksheets/sheet1.xml"),
                ("rId2", "worksheet", "/xl/worksheets/sheet2.xml"),
                ("rId3", "worksheet", "worksheets/sheet3.xml"),
                ("rId4", "sharedStrings", "sharedStrings.xml"),
                ("rId5", "styles", "styles.xml"))),
            ("xl/sharedStrings.xml", $"""
                <sst xmlns="{Main}">
                <si><r><rPr><b/></rPr><t xml:space="preserve">CONTROLE </t></r><r><t>DE ESTOQUE</t></r></si>
                <si><t>Calça</t><rPh sb="0" eb="1"><t>KARUSA</t></rPh></si>
                <si><t>Código de barras</t></si><si><t>Produto</t></si><si><t>Valor unit. varejo</t></si><si><t>Estoque</t></si>
                </sst>
                """),
            ("xl/styles.xml", $"""
                <styleSheet xmlns="{Main}">
                <numFmts count="2"><numFmt numFmtId="164" formatCode="0000000000000"/><numFmt numFmtId="165" formatCode="dd/mm/yyyy\ hh:mm"/></numFmts>
                <cellStyleXfs count="1"><xf numFmtId="0"/></cellStyleXfs>
                <cellXfs count="5"><xf numFmtId="0"/><xf numFmtId="14"/><xf numFmtId="164"/><xf numFmtId="165"/><xf numFmtId="4"/></cellXfs>
                </styleSheet>
                """),
            ("xl/worksheets/sheet1.xml", Sheet("""<row r="2"><c r="B2" t="inlineStr"><is><t>Bem-vindo</t></is></c></row>""")),
            ("xl/worksheets/sheet2.xml", Sheet("""<row r="1"><c r="A1" t="s"><v>2</v></c><c r="B1" t="s"><v>3</v></c><c r="C1" t="s"><v>4</v></c><c r="D1" t="s"><v>5</v></c></row><row r="2"><c r="A2" t="inlineStr"><is><t>Velho</t></is></c></row>""")),
            ("xl/worksheets/sheet3.xml", Sheet($"""
                <row r="1"><c r="A1" t="s"><v>0</v></c></row>
                <row r="3"><c r="A3" t="s"><v>2</v></c><c r="B3" t="s"><v>3</v></c><c r="D3" t="s"><v>4</v></c><c r="E3" t="s"><v>5</v></c>
                  <c r="F3" t="inlineStr"><is><t>Cadastro</t></is></c><c r="G3" t="inlineStr"><is><t>Ativo</t></is></c></row>
                <row r="4"><c r="A4"><v>7891234567895</v></c><c r="B4" t="inlineStr"><is><t> Camiseta </t></is></c><c r="D4" s="4"><v>59.899999999999999</v></c>
                  <c r="E4"><f>SUM(1,2)</f><v>3</v></c><c r="F4" s="1"><v>{Today}</v></c><c r="G4" t="b"><v>1</v></c></row>
                <row r="5"><c r="A5" s="2"><v>789</v></c><c r="B5" t="s"><v>1</v></c><c r="D5" t="e"><v>#DIV/0!</v></c><c r="E5" t="str"><v></v></c>
                  <c r="F5" s="3"><v>{Today}.5</v></c><c r="G5" s="1"/></row>
                <row r="6"><c r="A6" s="1"/><c r="B6" s="2"/></row>
                <row><c t="inlineStr"><is><t>Sem referência</t></is></c><c t="inlineStr"><is><t>Outro</t></is></c></row>
                """)));

        // Os cabeçalhos conhecidos decidem a aba e a linha; no empate, a aba visível ganha da escondida.
        string[] known = ["codigo de barras", "produto", "valor unit varejo", "estoque"];
        var result = SpreadsheetReader.Read(content, headers => headers.Count(header => known.Contains(CsvValues.Simplify(header))));
        Assert.True(result.Succeeded, result.ErrorMessage);
        var table = result.Value!;
        Assert.Equal(("Estoque", 3, "aba \"Estoque\" · cabeçalho na linha 3"), (table.Sheet, table.HeaderLine, table.Description));
        Assert.Equal(["Código de barras", "Produto", "Coluna 3", "Valor unit. varejo", "Estoque", "Cadastro", "Ativo"], table.Headers);
        Assert.Equal([4, 5, 7], table.Rows.Select(row => row.Line));
        Assert.Equal(["7891234567895", "Camiseta", string.Empty, "59,90", "3", "14/12/2026", "Sim"], table.Rows[0].Cells);
        Assert.Equal(["0000000000789", "Calça", string.Empty, "#DIV/0!", string.Empty, "14/12/2026 12:00"], table.Rows[1].Cells);
        Assert.Equal(["Sem referência", "Outro"], table.Rows[2].Cells);

        // Sem saber os cabeçalhos, vale a primeira linha preenchida da primeira aba visível: a capa, que não tem dados.
        var plain = XlsxReader.Read(content);
        Assert.Equal(("csv.rows", "A aba \"Capa\" só tem o cabeçalho, sem nenhuma linha de dados."), (plain.Issues[0].Code, plain.ErrorMessage));
    }

    [Fact]
    public void Datas_do_Mac_contam_a_partir_de_1904()
    {
        var serial = (new DateTime(2026, 12, 14).ToOADate() - 1462).ToString(CultureInfo.InvariantCulture);
        var content = Package(
            ("xl/workbook.xml", $"""<workbook xmlns="{Main}" xmlns:r="{Relations}"><workbookPr date1904="1"/><sheets><sheet name="Datas" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
            ("xl/_rels/workbook.xml.rels", Rels(("rId1", "worksheet", "worksheets/sheet1.xml"), ("rId2", "styles", "styles.xml"))),
            ("xl/styles.xml", $"""<styleSheet xmlns="{Main}"><cellXfs><xf numFmtId="0"/><xf numFmtId="14"/></cellXfs></styleSheet>"""),
            ("xl/worksheets/sheet1.xml", Sheet($"""
                <row r="1"><c r="A1" t="inlineStr"><is><t>Data</t></is></c><c r="B1" t="inlineStr"><is><t>Hora</t></is></c></row>
                <row r="2"><c r="A2" s="1"><v>{serial}</v></c><c r="B2" t="d"><v>2026-12-14T09:30:00</v></c></row>
                """)));

        var table = Read(content);
        Assert.Equal("Datas", table.Sheet);
        Assert.Equal(["14/12/2026", "14/12/2026 09:30"], table.Rows[0].Cells);
    }

    [Fact]
    public void Arquivos_que_nao_sao_planilhas_legiveis_explicam_o_que_fazer()
    {
        Assert.Equal("xlsx.legacy", SpreadsheetReader.Read([0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]).Issues[0].Code);
        Assert.Equal("xlsx.invalid", SpreadsheetReader.Read([(byte)'P', (byte)'K', 3, 4, 20, 0, 0]).Issues[0].Code);
        Assert.Equal("xlsx.ods", SpreadsheetReader.Read(Package(("mimetype", "application/vnd.oasis.opendocument.spreadsheet"))).Issues[0].Code);
        Assert.Equal("xlsx.binary", SpreadsheetReader.Read(Package(("_rels/.rels", Rels(("rId1", "officeDocument", "xl/workbook.bin"))))).Issues[0].Code);

        var document = Package(("_rels/.rels", Rels(("rId1", "officeDocument", "word/document.xml"))), ("word/document.xml", "<document/>"));
        Assert.Equal("xlsx.invalid", SpreadsheetReader.Read(document).Issues[0].Code);

        var empty = Package(
            ("xl/workbook.xml", $"""<workbook xmlns="{Main}" xmlns:r="{Relations}"><sheets><sheet name="Plan1" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
            ("xl/_rels/workbook.xml.rels", Rels(("rId1", "worksheet", "worksheets/sheet1.xml"))),
            ("xl/worksheets/sheet1.xml", Sheet(string.Empty)));
        Assert.Equal("csv.empty", SpreadsheetReader.Read(empty).Issues[0].Code);

        var header = new XlsxSheet("Clientes", ["Nome"]).ToFile("Clientes").Content;
        var refused = SpreadsheetReader.Read(header);
        Assert.Equal(("csv.rows", "A aba \"Clientes\" só tem o cabeçalho, sem nenhuma linha de dados."), (refused.Issues[0].Code, refused.ErrorMessage));

        // O CSV continua aceito.
        var csv = SpreadsheetReader.Read(Encoding.UTF8.GetBytes("Nome;Cidade\nBia;Fortaleza\n")).Value!;
        Assert.Equal(("UTF-8 · separador ponto e vírgula", null), (csv.Description, csv.Sheet));
        Assert.Equal(["Bia", "Fortaleza"], csv.Rows[0].Cells);
    }

    private static CsvTable Read(byte[] content)
    {
        var result = SpreadsheetReader.Read(content);
        Assert.True(result.Succeeded, result.ErrorMessage);
        return result.Value!;
    }

    private static string Sheet(string rows) => $"""<worksheet xmlns="{Main}"><sheetData>{rows}</sheetData></worksheet>""";

    private static string Rels(params (string Id, string Type, string Target)[] relations)
    {
        var items = string.Concat(relations.Select(relation => $"""<Relationship Id="{relation.Id}" Type="{Relations}/{relation.Type}" Target="{relation.Target}"/>"""));
        return $"""<Relationships xmlns="{PackageRelations}">{items}</Relationships>""";
    }

    private static byte[] Package(params (string Path, string Content)[] parts)
    {
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in parts)
            {
                using var writer = new StreamWriter(archive.CreateEntry(path).Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
        }

        return memory.ToArray();
    }

    private static string Part(byte[] content, string path)
    {
        using var archive = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry(path)!.Open());
        return reader.ReadToEnd();
    }
}
