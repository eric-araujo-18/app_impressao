using System.IO.Compression;
using System.Xml.Linq;
using LabelStudio.Application.Exchange;

namespace StockManager.IntegrationTests.Support;

/// <summary>Planilhas do Excel gravadas pelo programa, lidas com os valores como o Excel os mostra.</summary>
internal static class ExportedSheet
{
    /// <summary>Cabeçalho e linhas; o teste falha se a planilha não puder ser lida.</summary>
    public static CsvTable Read(byte[] content)
    {
        var result = XlsxReader.Read(content);

        // A importação recusa a planilha só com o cabeçalho, mas a exportação a grava quando não há dados.
        if (result.Issues is [{ Code: "csv.rows" }])
        {
            using var archive = new ZipArchive(new MemoryStream(content), ZipArchiveMode.Read);
            using var stream = archive.GetEntry("xl/worksheets/sheet1.xml")!.Open();
            var main = XNamespace.Get("http://schemas.openxmlformats.org/spreadsheetml/2006/main");
            var header = XDocument.Load(stream).Descendants(main + "row").First();
            return new CsvTable([.. header.Descendants(main + "t").Select(text => text.Value)], [], "Excel", '\0');
        }

        Assert.True(result.Succeeded, result.ErrorMessage);
        return result.Value!;
    }

    /// <summary>Cada linha, a do cabeçalho primeiro, com as células separadas por ponto e vírgula.</summary>
    public static IReadOnlyList<string> Lines(byte[] content)
    {
        var table = Read(content);
        return [string.Join(';', table.Headers), .. table.Rows.Select(row => string.Join(';', table.Headers.Select((_, index) => row[index])))];
    }
}
