using LabelStudio.Application.Printing;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Presets;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Printing;

/// <summary>
/// A etiqueta que a impressora desenharia a partir dos comandos é idêntica, ponto a ponto, à mostrada na visualização.
/// </summary>
public sealed class NativeOutputFidelityTests
{
    private static readonly PrintingFixture Printing = new();

    public static TheoryData<string, PrinterLanguage, int> Cases
    {
        get
        {
            var cases = new TheoryData<string, PrinterLanguage, int>();
            foreach (var name in CreateDocuments().Keys)
            {
                cases.Add(name, PrinterLanguage.Zpl, 203);
                cases.Add(name, PrinterLanguage.Zpl, 300);
                cases.Add(name, PrinterLanguage.Epl, 203);
                cases.Add(name, PrinterLanguage.Pplb, 300);
            }

            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Comandos_reproduzem_exatamente_a_visualizacao(string name, PrinterLanguage language, int dpi)
    {
        var plan = Printing.Plan(CreateDocuments()[name], PrintingFixture.CreateElgin(language, dpi));
        Assert.DoesNotContain(plan.Issues, issue => issue.Severity == IssueSeverity.Error);
        AssertSameImages(plan, Print(plan));
    }

    [Theory]
    [InlineData(PrinterLanguage.Zpl)]
    [InlineData(PrinterLanguage.Epl)]
    public void Envio_como_imagem_unica_tambem_e_identico(PrinterLanguage language)
    {
        var printer = PrintingFixture.CreateElgin(language);
        printer.OutputStyle = NativeOutputStyle.FullGraphic;
        var plan = Printing.Plan(CreateDocuments()["Todos os elementos"], printer);
        AssertSameImages(plan, Print(plan));
    }

    [Fact]
    public void Pela_serial_as_imagens_seguem_em_hexadecimal_sem_mudar_o_resultado()
    {
        var printer = PrintingFixture.CreateElgin();
        printer.ConnectionKind = PrinterConnectionKind.Serial;
        printer.SerialPortName = "COM3";
        var plan = Printing.Plan(CreateDocuments()["Todos os elementos"], printer);
        var job = Printing.Service.GenerateCommands(plan)!;
        Assert.All(job.Data, value => Assert.InRange(value, (byte)0x0A, (byte)0x7E));
        AssertSameImages(plan, Print(plan));
    }

    [Theory]
    [InlineData(1.25, 0.5)]
    [InlineData(-0.5, -0.5)]
    public void Calibracao_chega_igual_aos_comandos(double offsetX, double offsetY)
    {
        var printer = PrintingFixture.CreateElgin();
        printer.OffsetXMm = offsetX;
        printer.OffsetYMm = offsetY;
        var plan = Printing.Plan(CreateDocuments()["Uma etiqueta"], printer);
        AssertSameImages(plan, Print(plan));
    }

    private static IReadOnlyList<VirtualLabel> Print(PrintPlan plan)
    {
        var data = Printing.Service.GenerateCommands(plan)!.Data;
        var page = plan.Scene.Pages[0];
        return plan.Printer.Language == PrinterLanguage.Zpl
            ? ZplInterpreter.Print(data, page.HeightDots)
            : EplInterpreter.Print(data, page.WidthDots, page.HeightDots);
    }

    private static void AssertSameImages(PrintPlan plan, IReadOnlyList<VirtualLabel> printed)
    {
        var preview = PrintingFixture.RenderPreview(plan);
        Assert.Equal(preview.Count, printed.Count);
        for (var index = 0; index < preview.Count; index++)
        {
            Assert.True(preview[index].CountBlackDots() > 0, "A etiqueta saiu em branco.");
            Assert.True(preview[index].HasSameContent(printed[index].Bitmap), $"Formulário {index + 1}: {Describe(preview[index], printed[index].Bitmap)}");
        }
    }

    private static string Describe(MonochromeBitmap expected, MonochromeBitmap actual)
    {
        if (expected.Width != actual.Width || expected.Height != actual.Height)
        {
            return $"tamanho {actual.Width}x{actual.Height} no lugar de {expected.Width}x{expected.Height}";
        }

        for (var y = 0; y < expected.Height; y++)
        {
            for (var x = 0; x < expected.Width; x++)
            {
                if (expected[x, y] != actual[x, y])
                {
                    return $"primeira diferença em ({x}, {y})";
                }
            }
        }

        return "iguais";
    }

    private static Dictionary<string, LabelDocument> CreateDocuments()
    {
        LabelContent[] contents = [Documents.Shirt, Documents.Pants, Documents.Shoes];
        var individual = new CompositionSettings { Count = 2, SpacingMm = 2, ContentMode = ContentMode.Individual };
        var documents = new Dictionary<string, LabelDocument>
        {
            ["Uma etiqueta"] = Documents.Simple(),
            ["Duas lado a lado, produtos diferentes"] = Documents.Simple(individual, contents[..2]),
            ["Duas lado a lado, repetidas"] = Documents.Simple(individual with { ContentMode = ContentMode.Repeat }),
            ["Três lado a lado"] = Small() with { Contents = contents, Composition = individual with { Count = 3 } },
            ["Três empilhadas no rolo"] = Documents.Simple(individual with { Count = 3, Arrangement = LabelArrangement.Stacked }, contents),
            ["Duas empilhadas no mesmo formulário"] = Documents.Simple(
                individual with { Arrangement = LabelArrangement.Stacked, StackedFeed = StackedFeed.SingleForm }, contents[..2]),
            ["Margem lateral do rolo"] = Documents.Simple(individual with { SideMarginMm = 1.6 }, contents[..2]),
            ["Girada 90"] = Rotated(LabelOrientation.Rotated90),
            ["Girada 180"] = Rotated(LabelOrientation.Rotated180),
            ["Girada 270"] = Rotated(LabelOrientation.Rotated270),
            ["Todos os elementos"] = AllElements(),
            ["EAN-13"] = SingleBarcode(BarcodeSymbology.Ean13, "5901234123457"),
            ["EAN-8"] = SingleBarcode(BarcodeSymbology.Ean8, "96385074"),
            ["UPC-A"] = SingleBarcode(BarcodeSymbology.UpcA, "036000291452"),
            ["CODE 39"] = SingleBarcode(BarcodeSymbology.Code39, "PROD-39 $"),
            ["CODE 128 com letras"] = SingleBarcode(BarcodeSymbology.Code128, "Abc-xyz/9"),
            ["CODE 128 com números"] = SingleBarcode(BarcodeSymbology.Code128, "12345678"),
            ["CODE 128 misto"] = SingleBarcode(BarcodeSymbology.Code128, "LOTE123456A"),
            ["CODE 128 com símbolos especiais"] = SingleBarcode(BarcodeSymbology.Code128, "A>B^C~D\\E\"F"),
        };
        foreach (var template in DefaultTemplates.Create())
        {
            documents[template.Name] = template.ToDocument([contents[0] with { StoreName = "Loja Exemplo", Barcode = "5901234123457" }]);
        }

        return documents;
    }

    private static LabelDocument Small() => new()
    {
        LabelSize = new SizeMm(33, 22),
        Elements =
        [
            Documents.Text(ElementKind.ProductName, new RectMm(1.5, 1.5, 30, 4)),
            Documents.Barcode(new RectMm(1, 6, 31, 14)),
        ],
    };

    private static LabelDocument Rotated(LabelOrientation orientation)
    {
        var upright = Documents.Simple();
        var size = orientation == LabelOrientation.Rotated180 ? upright.LabelSize : upright.LabelSize.Swap();
        return upright with { LabelSize = size, Orientation = orientation };
    }

    /// <summary>Inclui sobreposições, texto invertido e molduras, que não podem ser enviados como comandos simples.</summary>
    private static LabelDocument AllElements()
    {
        var inverted = Documents.Text(ElementKind.Price, new RectMm(4, 14, 30, 9), 18, TextAlignment.Center);
        inverted.Highlight = ElementHighlight.Inverted;
        inverted.IsBold = true;
        var boxed = Documents.Text(ElementKind.Size, new RectMm(40, 14, 14, 9), 16, TextAlignment.Center);
        boxed.Highlight = ElementHighlight.Box;
        boxed.StrokeMm = 0.5;
        var free = Documents.Text(ElementKind.StaticText, new RectMm(58, 4, 36, 6), 11, TextAlignment.Right);
        free.Text = "Promoção de verão ✓";
        free.IsItalic = true;
        return new LabelDocument
        {
            LabelSize = new SizeMm(100, 50),
            Elements =
            [
                new LabelElement { Kind = ElementKind.Frame, Bounds = new RectMm(1, 1, 98, 48), StrokeMm = 0.375 },
                Documents.Text(ElementKind.ProductName, new RectMm(4, 4, 50, 8), 14),
                free,
                new LabelElement { Kind = ElementKind.Line, Bounds = new RectMm(4, 12.5, 92, 0.25) },
                inverted,
                boxed,
                Documents.Text(ElementKind.Color, new RectMm(57, 14, 37, 9), 12),
                new LabelElement { Kind = ElementKind.Line, Bounds = new RectMm(50, 10, 0.5, 20) },
                Documents.Barcode(new RectMm(10, 28, 80, 18)),
            ],
            Contents = [Documents.Shirt],
        };
    }

    /// <summary>Um código sozinho, com os números visíveis, para conferir o comando próprio de cada formato.</summary>
    private static LabelDocument SingleBarcode(BarcodeSymbology symbology, string value) => new()
    {
        LabelSize = new SizeMm(70, 30),
        Elements = [Documents.Barcode(new RectMm(2, 2, 66, 24), symbology)],
        Contents = [new LabelContent { Barcode = value }],
    };
}
