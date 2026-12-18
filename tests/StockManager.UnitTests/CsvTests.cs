using System.Text;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;

namespace StockManager.UnitTests;

/// <summary>Planilhas CSV: formatos brasileiros, codificações, separadores, aspas e proteção contra fórmulas.</summary>
public sealed class CsvTests
{
    [Theory]
    [InlineData("1.234,56", 1234.56)]
    [InlineData("1234,56", 1234.56)]
    [InlineData("R$ 59,90", 59.90)]
    [InlineData("-R$ 5,00", -5)]
    [InlineData("-3", -3)]
    [InlineData("59.90", 59.90)]
    [InlineData("1.500", 1500)]
    [InlineData("0.500", 0.5)]
    [InlineData("1,234.56", 1234.56)]
    [InlineData("1.234.567", 1234567)]
    [InlineData(" 7 ", 7)]
    public void Numeros_no_formato_brasileiro_e_no_internacional(string text, decimal expected)
    {
        Assert.True(CsvValues.TryParseDecimal(text, out var value), text);
        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1,2,3")]
    [InlineData("12.34,5")]
    [InlineData("1.2.3")]
    [InlineData("R$")]
    [InlineData("5 peças")]
    public void Recusa_o_que_nao_e_numero(string text) => Assert.False(CsvValues.TryParseDecimal(text, out _));

    [Theory]
    [InlineData("14/12/2026", 2026, 12, 14)]
    [InlineData("1/2/26", 2026, 2, 1)]
    [InlineData("2026-12-14", 2026, 12, 14)]
    [InlineData("14/12/2026 10:30", 2026, 12, 14)]
    [InlineData("2026-12-14T10:30:00", 2026, 12, 14)]
    public void Datas_brasileiras_e_iso(string text, int year, int month, int day)
    {
        Assert.True(CsvValues.TryParseDate(text, out var date));
        Assert.Equal(new DateOnly(year, month, day), date);
    }

    [Theory]
    [InlineData("31/02/2026")]
    [InlineData("12/31/2026")]
    [InlineData("amanhã")]
    public void Recusa_datas_que_nao_existem(string text) => Assert.False(CsvValues.TryParseDate(text, out _));

    [Theory]
    [InlineData("Sim", true)]
    [InlineData("s", true)]
    [InlineData("Ativo", true)]
    [InlineData("1", true)]
    [InlineData("não", false)]
    [InlineData("NAO", false)]
    [InlineData("Inativa", false)]
    [InlineData("0", false)]
    public void Sim_e_nao_com_ou_sem_acento(string text, bool expected)
    {
        Assert.True(CsvValues.TryParseBool(text, out var value));
        Assert.Equal(expected, value);
        Assert.False(CsvValues.TryParseBool("talvez", out _));
    }

    [Fact]
    public void Valores_exportados_como_o_excel_em_portugues_le()
    {
        Assert.Equal("1234,50", CsvValues.Money(1234.5m));
        Assert.Equal(string.Empty, CsvValues.Money(null));
        Assert.Equal("1,5", CsvValues.Quantity(1.5m));
        Assert.Equal("2", CsvValues.Quantity(2.000m));
        Assert.Equal("05/03/2026", CsvValues.Date(new DateOnly(2026, 3, 5)));
        var zone = TimeZoneInfo.CreateCustomTimeZone("Teste", TimeSpan.FromHours(-3), "Brasília", "Brasília");
        Assert.Equal("14/12/2026 09:30", CsvValues.DateTime(new DateTime(2026, 12, 14, 12, 30, 0, DateTimeKind.Utc), zone));
        Assert.Equal("Não", CsvValues.Bool(false));
    }

    [Fact]
    public void Formula_ganha_apostrofo_mas_numero_negativo_nao()
    {
        Assert.Equal("'=SOMA(A1:A9)", CsvSheet.Escape("=SOMA(A1:A9)"));
        Assert.Equal("'@usuario", CsvSheet.Escape("@usuario"));
        Assert.Equal("'+55 85", CsvSheet.Escape("+55 85"));
        Assert.Equal("-5,00", CsvSheet.Escape("-5,00"));
        Assert.Equal("\"Camisa; azul\"", CsvSheet.Escape("Camisa; azul"));
        Assert.Equal("\"Polo \"\"slim\"\"\"", CsvSheet.Escape("Polo \"slim\""));
        Assert.Equal("Camiseta", CsvSheet.Escape("Camiseta"));
    }

    [Fact]
    public void Planilha_exportada_volta_igual_na_leitura()
    {
        var sheet = new CsvSheet(["Nome", "Observações", "Preço"]);
        sheet.Add("Camisa; azul", "Lavar à mão\nNão torcer", "59,90");
        sheet.Add("=1+1", "Diz \"oi\"", "-5,00");
        var file = sheet.ToFile("Produtos");

        Assert.Equal("Produtos.csv", file.FileName);
        Assert.Equal(2, file.Rows);
        Assert.Equal(Encoding.UTF8.GetPreamble(), file.Content[..3]);
        var table = Read(file.Content);
        Assert.Equal(';', table.Separator);
        Assert.Equal("UTF-8", table.EncodingName);
        Assert.Equal(["Nome", "Observações", "Preço"], table.Headers);
        Assert.Equal(["Camisa; azul", "Lavar à mão\nNão torcer", "59,90"], table.Rows[0].Cells);
        Assert.Equal(["=1+1", "Diz \"oi\"", "-5,00"], table.Rows[1].Cells);
        Assert.Equal(2, table.Rows[0].Line);
        Assert.Equal(4, table.Rows[1].Line);
    }

    [Fact]
    public void Reconhece_windows_1252_com_virgula()
    {
        var latin = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
        var table = Read(latin.GetBytes("Descrição,Preço\r\nCalça,\"129,90\"\r\n"));

        Assert.Equal("Windows-1252", table.EncodingName);
        Assert.Equal(',', table.Separator);
        Assert.Equal(["Descrição", "Preço"], table.Headers);
        Assert.Equal(["Calça", "129,90"], table.Rows[0].Cells);
    }

    [Fact]
    public void Reconhece_utf16_com_tabulacao_e_utf8_sem_marca()
    {
        var unicode = Read([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("Nome\tCor\nSaia\tVermelha\n")]);
        Assert.Equal("UTF-16", unicode.EncodingName);
        Assert.Equal('\t', unicode.Separator);
        Assert.Equal(["Saia", "Vermelha"], unicode.Rows[0].Cells);

        var plain = Read(Encoding.UTF8.GetBytes("Nome;Preço\nBoné;35\n\n;\n"));
        Assert.Equal("UTF-8", plain.EncodingName);
        Assert.Equal(["Nome", "Preço"], plain.Headers);
        Assert.Single(plain.Rows);
    }

    [Fact]
    public void Separador_declarado_e_cabecalhos_vazios_ou_repetidos()
    {
        var table = Read(Encoding.UTF8.GetBytes("sep=,\nNome,,Nome\nMeia,1,2\n"));

        Assert.Equal(',', table.Separator);
        Assert.Equal(["Nome", "Coluna 2", "Nome (2)"], table.Headers);
        Assert.Equal(3, table.Rows[0].Line);
        Assert.Equal(string.Empty, table.Rows[0][7]);
    }

    [Fact]
    public void Recusa_pasta_de_trabalho_arquivo_vazio_e_so_cabecalho()
    {
        Assert.Equal("csv.workbook", CsvReader.Read([(byte)'P', (byte)'K', 3, 4, 20]).Issues[0].Code);
        Assert.Equal("csv.empty", CsvReader.Read([]).Issues[0].Code);
        Assert.Equal("csv.empty", CsvReader.Read(Encoding.UTF8.GetBytes(" ;\r\n;")).Issues[0].Code);
        Assert.Equal("csv.rows", CsvReader.Read(Encoding.UTF8.GetBytes("Nome;Preço\r\n")).Issues[0].Code);
    }

    [Fact]
    public void Notacao_cientifica_do_excel_e_reconhecida()
    {
        Assert.True(CsvValues.IsScientific("7,89123E+12"));
        Assert.True(CsvValues.IsScientific("1.23457E+10"));
        Assert.False(CsvValues.IsScientific("7891234567895"));
        Assert.False(CsvValues.IsScientific("12E45"));
        Assert.False(CsvValues.IsScientific("ABC-1"));
    }

    [Fact]
    public void Colunas_associadas_pelo_nome_ou_por_um_nome_conhecido()
    {
        var columns = ImportFields.Suggest(ImportFields.Product.All, ["Cód.", "Descrição", "Preço", "Qtd", "EAN", "Tam.", "Código do produto"]);

        Assert.Equal(0, columns[ImportFields.Product.VariationCode]);
        Assert.Equal(1, columns[ImportFields.Product.Name]);
        Assert.False(columns.ContainsKey(ImportFields.Product.Description));
        Assert.Equal(2, columns[ImportFields.Product.Price]);
        Assert.Equal(3, columns[ImportFields.Product.Stock]);
        Assert.Equal(4, columns[ImportFields.Product.Barcode]);
        Assert.Equal(5, columns[ImportFields.Product.Size]);
        Assert.Equal(6, columns[ImportFields.Product.Code]);

        var customers = ImportFields.Suggest(ImportFields.Customer.All, ["Nome completo", "CPF", "E-mail", "Celular"]);
        Assert.Equal([0, 1, 2, 3], new[] { "name", "document", "email", "phone" }.Select(key => customers[key]));
    }

    private static CsvTable Read(byte[] content)
    {
        var result = CsvReader.Read(content);
        Assert.True(result.Succeeded, result.ErrorMessage);
        return result.Value!;
    }
}
