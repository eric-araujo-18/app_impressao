using System.Text;
using LabelStudio.Application.Printing;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Printing;

/// <summary>Comandos de configuração, quantidade e formato de cada linguagem.</summary>
public sealed class CommandStructureTests
{
    private static readonly PrintingFixture Printing = new();

    private static string Generate(PrinterConfiguration printer, LabelDocument? document = null, int copies = 1)
    {
        var plan = Printing.Plan(document ?? Documents.Simple(), printer, copies);
        return Encoding.Latin1.GetString(Printing.Service.GenerateCommands(plan)!.Data);
    }

    private static PrinterConfiguration Create(PrinterLanguage language, Action<PrinterConfiguration>? configure = null)
    {
        var printer = PrintingFixture.CreateElgin(language);
        configure?.Invoke(printer);
        return printer;
    }

    [Fact]
    public void ZPL_sem_ajustes_mantem_o_que_esta_gravado_na_impressora()
    {
        var text = Generate(Create(PrinterLanguage.Zpl));
        Assert.StartsWith("^XA\r\n^PW400\r\n^XZ\r\n^XA\r\n^LH0,0\r\n", text, StringComparison.Ordinal);
        Assert.DoesNotContain("^MT", text, StringComparison.Ordinal);
        Assert.DoesNotContain("^MN", text, StringComparison.Ordinal);
        Assert.DoesNotContain("^PR", text, StringComparison.Ordinal);
        Assert.DoesNotContain("~SD", text, StringComparison.Ordinal);
        Assert.EndsWith("^PQ1\r\n^XZ\r\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ZPL_envia_os_ajustes_escolhidos()
    {
        var text = Generate(Create(PrinterLanguage.Zpl, printer =>
        {
            printer.SpeedIps = 3;
            printer.Darkness = 8;
            printer.Sensing = MediaSensing.Gap;
            printer.Method = PrintMethod.ThermalTransfer;
            printer.PostPrint = PostPrintAction.TearOff;
            printer.TearOffAdjustMm = -1.5;
        }));
        foreach (var command in new[] { "^PW400", "^MTT", "^MNY", "~TA-012", "^MMT", "^PR3", "~SD08" })
        {
            Assert.Contains(command + "\r\n", text, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(MediaSensing.BlackMark, "^MNM\r\n")]
    [InlineData(MediaSensing.Continuous, "^MNN^LL264\r\n")]
    public void ZPL_seleciona_o_sensor(MediaSensing sensing, string expected) =>
        Assert.Contains(expected, Generate(Create(PrinterLanguage.Zpl, printer => printer.Sensing = sensing)), StringComparison.Ordinal);

    [Fact]
    public void Copias_sao_repetidas_pela_propria_impressora()
    {
        Assert.Contains("^PQ250\r\n", Generate(Create(PrinterLanguage.Zpl), copies: 250), StringComparison.Ordinal);
        Assert.EndsWith("P250\n", Generate(Create(PrinterLanguage.Epl), copies: 250), StringComparison.Ordinal);
        Assert.Contains("Q0250\r", Generate(Create(PrinterLanguage.Ppla), copies: 250), StringComparison.Ordinal);
    }

    [Fact]
    public void Copias_de_produtos_diferentes_saem_agrupadas_por_composicao()
    {
        var document = Documents.Simple(
            new CompositionSettings { Count = 1, ContentMode = ContentMode.Individual }, Documents.Shirt, Documents.Pants);
        var plan = Printing.Plan(document, copies: 3);
        var labels = ZplInterpreter.Print(Printing.Service.GenerateCommands(plan)!.Data, 240);
        Assert.Equal([3, 3], labels.Select(label => label.Quantity));
        Assert.Equal(6, plan.TotalLabels);
    }

    [Fact]
    public void Composicao_empilhada_com_produtos_diferentes_e_repetida_inteira()
    {
        var document = Documents.Simple(
            new CompositionSettings { Count = 2, SpacingMm = 3, Arrangement = LabelArrangement.Stacked, ContentMode = ContentMode.Individual },
            Documents.Shirt,
            Documents.Pants);
        var labels = ZplInterpreter.Print(Printing.Service.GenerateCommands(Printing.Plan(document, copies: 2))!.Data, 240);
        Assert.Equal(4, labels.Count);
        Assert.True(labels[0].Bitmap.HasSameContent(labels[2].Bitmap));
        Assert.True(labels[1].Bitmap.HasSameContent(labels[3].Bitmap));
        Assert.False(labels[0].Bitmap.HasSameContent(labels[1].Bitmap));
    }

    [Fact]
    public void Composicao_empilhada_repetida_vira_um_formulario_com_quantidade()
    {
        var document = Documents.Simple(new CompositionSettings { Count = 3, SpacingMm = 3, Arrangement = LabelArrangement.Stacked });
        var labels = ZplInterpreter.Print(Printing.Service.GenerateCommands(Printing.Plan(document, copies: 2))!.Data, 240);
        Assert.Equal(6, Assert.Single(labels).Quantity);
    }

    [Fact]
    public void EPL_usa_a_origem_a_esquerda_e_informa_formulario_e_gap()
    {
        var text = Generate(Create(PrinterLanguage.Epl, printer =>
        {
            printer.SpeedIps = 3;
            printer.Darkness = 30;
            printer.Method = PrintMethod.DirectThermal;
        }));

        // A linha vazia inicial descarta um comando incompleto que tenha ficado no buffer.
        Assert.StartsWith("\nN\nR0,0\nZT\nS3\nD15\nOD\nN\nQ240,24\n", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PrinterLanguage.Epl, "OD,P\n")]
    [InlineData(PrinterLanguage.Pplb, "OD,N\n")]
    public void Peel_Off_tem_opcoes_diferentes_em_EPL_e_PPLB(PrinterLanguage language, string expected) =>
        Assert.Contains(
            expected,
            Generate(Create(language, printer =>
            {
                printer.Method = PrintMethod.DirectThermal;
                printer.PostPrint = PostPrintAction.PeelOff;
            })),
            StringComparison.Ordinal);

    [Fact]
    public void Empilhadas_em_adesivos_separados_usam_o_espaco_da_composicao_como_gap()
    {
        var document = Documents.Simple(new CompositionSettings { Count = 2, SpacingMm = 2.5, Arrangement = LabelArrangement.Stacked });
        Assert.Contains("Q240,20\n", Generate(Create(PrinterLanguage.Epl), document), StringComparison.Ordinal);
    }

    [Fact]
    public void PPLA_usa_milimetros_e_devolve_a_unidade_ao_final()
    {
        var text = Generate(Create(PrinterLanguage.Ppla, printer =>
        {
            printer.SpeedIps = 2;
            printer.Darkness = 15;
        }));
        Assert.StartsWith("\x02m\r\x02M0630\r\x02KW0500\r\x02L\rD11\rA2\rH10\rPC\r", text, StringComparison.Ordinal);
        Assert.EndsWith("Q0001\rE\r\x02n\r", text, StringComparison.Ordinal);

        // Fonte interna 9, 8 pt, posição a partir do canto inferior esquerdo, sem acentos.
        Assert.Matches("1911002[0-9]{8}Camiseta basica\r", text);
        Assert.Matches("1e[0-9A-O]{2}[0-9]{11}BCAM001\r", text);
    }

    [Fact]
    public void PPLA_avisa_que_o_resultado_e_aproximado_e_recusa_etiqueta_girada()
    {
        var printer = Create(PrinterLanguage.Ppla);
        Assert.Contains(Printing.Plan(Documents.Simple(), printer).Issues, issue => issue.Code == "ppla.fonts");

        var rotated = Documents.Simple() with { LabelSize = new SizeMm(30, 50), Orientation = LabelOrientation.Rotated90 };
        Assert.False(Printing.Plan(rotated, printer).CanPrint);
    }

    [Fact]
    public void Listagem_legivel_resume_os_dados_binarios()
    {
        var listing = Printing.Service.GenerateCommands(Printing.Plan(Documents.Simple()))!.Listing;
        Assert.Contains("bytes de imagem]^FS", listing, StringComparison.Ordinal);
        Assert.DoesNotContain(listing, character => char.IsControl(character) && character is not ('\r' or '\n'));
    }

    [Fact]
    public void Textos_do_usuario_nunca_viram_comandos()
    {
        // O nome segue como imagem; o código de barras com ^ e ~ é escapado ou recusado.
        var content = new LabelContent { ProductName = "^XA^JUS^XZ", Barcode = "A^XZ~JR" };
        var plan = Printing.Plan(Documents.Simple(null, content) with { LabelSize = new SizeMm(80, 30), Elements =
        [
            Documents.Text(ElementKind.ProductName, new RectMm(2, 2, 46, 5), 9),
            Documents.Barcode(new RectMm(2, 10, 76, 15)),
        ] });
        var text = Encoding.Latin1.GetString(Printing.Service.GenerateCommands(plan)!.Data);
        Assert.True(plan.CanPrint);
        Assert.DoesNotContain("^JUS", text, StringComparison.Ordinal);
        Assert.DoesNotContain("~JR", text, StringComparison.Ordinal);
        Assert.Contains("^FD>:A><XZ>=JR^FS", text, StringComparison.Ordinal);
    }
}
