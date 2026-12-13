using System.IO.Compression;
using System.Text;

namespace LabelStudio.IntegrationTests.Support;

/// <summary>Menor documento XPS válido, com um retângulo em uma página de 50 × 30 mm.</summary>
internal static class XpsPackage
{
    private const string Schema = "http://schemas.microsoft.com/xps/2005/06";

    public static byte[] CreateSinglePage()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(archive, "[Content_Types].xml", """
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                  <Default Extension="fdseq" ContentType="application/vnd.ms-package.xps-fixeddocumentsequence+xml"/>
                  <Default Extension="fdoc" ContentType="application/vnd.ms-package.xps-fixeddocument+xml"/>
                  <Default Extension="fpage" ContentType="application/vnd.ms-package.xps-fixedpage+xml"/>
                </Types>
                """);
            Add(archive, "_rels/.rels", $"""
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="R1" Type="{Schema}/fixedrepresentation" Target="/FixedDocumentSequence.fdseq"/>
                </Relationships>
                """);
            Add(archive, "FixedDocumentSequence.fdseq", $"""
                <FixedDocumentSequence xmlns="{Schema}"><DocumentReference Source="/Documents/1/FixedDocument.fdoc"/></FixedDocumentSequence>
                """);
            Add(archive, "Documents/1/FixedDocument.fdoc", $"""
                <FixedDocument xmlns="{Schema}"><PageContent Source="/Documents/1/Pages/1.fpage"/></FixedDocument>
                """);
            Add(archive, "Documents/1/Pages/1.fpage", $"""
                <FixedPage xmlns="{Schema}" xml:lang="pt-BR" Width="189" Height="113"><Path Fill="#FF000000" Data="M 10,10 L 100,10 100,20 10,20 Z"/></FixedPage>
                """);
        }

        return stream.ToArray();
    }

    private static void Add(ZipArchive archive, string name, string content)
    {
        using var entry = archive.CreateEntry(name).Open();
        entry.Write(Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + content.Trim()));
    }
}
