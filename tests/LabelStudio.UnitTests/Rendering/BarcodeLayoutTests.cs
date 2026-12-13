using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Rendering;

/// <summary>Dimensões físicas do código de barras na etiqueta.</summary>
public sealed class BarcodeLayoutTests
{
    private static (SceneBarcode? Barcode, IReadOnlyList<ValidationIssue> Issues) Layout(
        LabelElement element,
        string value,
        PrintResolution? resolution = null)
    {
        var document = new LabelDocument
        {
            LabelSize = new SizeMm(100, 40),
            Elements = [element],
            Contents = [new LabelContent { Barcode = value }],
        };
        var scene = Engine.Layout.LayoutComposition(document, resolution ?? PrintResolution.Dpi203);
        return (scene.Pages[0].Items.OfType<SceneBarcode>().SingleOrDefault(), scene.Issues);
    }

    [Theory]
    [InlineData(30, 2)]
    [InlineData(45, 3)]
    [InlineData(60, 4)]
    [InlineData(90, 4)]
    public void Modulo_tem_um_numero_inteiro_de_pontos_e_cresce_com_a_caixa(double widthMm, int expectedDots)
    {
        // EAN-13 ocupa 113 módulos com as zonas de silêncio; acima de 0,5 mm por módulo não há ganho de leitura.
        var (barcode, _) = Layout(Documents.Barcode(new RectMm(2, 2, widthMm, 20), BarcodeSymbology.Ean13), "5901234123457");
        Assert.Equal(expectedDots, barcode!.ModuleDots);
        Assert.Equal(95 * expectedDots, barcode.Bars.Width);
    }

    [Fact]
    public void Zonas_de_silencio_ficam_dentro_da_caixa()
    {
        var (barcode, _) = Layout(Documents.Barcode(new RectMm(2, 2, 30, 20), BarcodeSymbology.Ean13), "5901234123457");
        Assert.True(barcode!.Bars.X >= 11 * barcode.ModuleDots);
        Assert.True(barcode.LocalWidth - barcode.Bars.Right >= 7 * barcode.ModuleDots);
    }

    [Fact]
    public void Espessura_escolhida_pelo_usuario_e_respeitada()
    {
        var element = Documents.Barcode(new RectMm(2, 2, 90, 20), BarcodeSymbology.Ean13);
        element.BarcodeModuleMm = 0.25;
        Assert.Equal(2, Layout(element, "5901234123457").Barcode!.ModuleDots);
    }

    [Fact]
    public void Codigo_que_nao_cabe_com_barras_legiveis_e_um_erro_com_a_largura_necessaria()
    {
        var (barcode, issues) = Layout(Documents.Barcode(new RectMm(2, 2, 20, 20), BarcodeSymbology.Ean13), "5901234123457");
        Assert.Null(barcode);
        var issue = Assert.Single(issues);
        Assert.Equal("barcode.width", issue.Code);
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Contains("28,3 mm", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Em_300_dpi_barras_muito_finas_geram_aviso()
    {
        var (barcode, issues) = Layout(
            Documents.Barcode(new RectMm(2, 2, 20, 20), BarcodeSymbology.Ean13), "5901234123457", PrintResolution.Dpi300);
        Assert.Equal(2, barcode!.ModuleDots);
        Assert.Contains(issues, issue => issue.Code == "barcode.thin" && issue.Severity == IssueSeverity.Warning);
    }

    [Theory]
    [InlineData(2.5, "barcode.height", IssueSeverity.Error)]
    [InlineData(6, "barcode.low", IssueSeverity.Warning)]
    public void Altura_insuficiente_e_sinalizada(double heightMm, string expectedCode, IssueSeverity expectedSeverity)
    {
        var (_, issues) = Layout(Documents.Barcode(new RectMm(2, 2, 60, heightMm)), "CAM001");
        Assert.Contains(issues, issue => issue.Code == expectedCode && issue.Severity == expectedSeverity);
    }

    [Fact]
    public void Ocultar_os_numeros_devolve_o_espaco_para_as_barras()
    {
        var bounds = new RectMm(2, 2, 60, 15);
        var visible = Layout(Documents.Barcode(bounds), "CAM001").Barcode!;
        var hidden = Layout(Documents.Barcode(bounds, showText: false), "CAM001").Barcode!;
        Assert.Single(visible.TextLines);
        Assert.Empty(hidden.TextLines);
        Assert.Equal(120, hidden.Bars.Height);
        Assert.True(visible.Bars.Height < hidden.Bars.Height);
    }

    [Fact]
    public void Numeros_do_EAN13_seguem_o_agrupamento_padrao()
    {
        var (barcode, _) = Layout(Documents.Barcode(new RectMm(2, 2, 45, 20), BarcodeSymbology.Ean13), "5901234123457");
        Assert.Equal(["5", "901234", "123457"], barcode!.TextLines.Select(line => line.Text));
        Assert.True(barcode.TextLines[0].X + barcode.TextLines[0].Width < barcode.Bars.X);

        // Seis traços de guarda prolongados: dois em cada borda e dois no centro.
        Assert.Equal(6, barcode.GuardExtensions.Count);
    }

    [Theory]
    [InlineData(TextAlignment.Left)]
    [InlineData(TextAlignment.Center)]
    [InlineData(TextAlignment.Right)]
    public void Alinhamento_posiciona_o_codigo_na_caixa(TextAlignment alignment)
    {
        var element = Documents.Barcode(new RectMm(2, 2, 90, 20), BarcodeSymbology.Ean13);
        element.BarcodeModuleMm = 0.25;
        element.Alignment = alignment;
        var barcode = Layout(element, "5901234123457").Barcode!;
        var total = 113 * 2;
        var expected = alignment switch
        {
            TextAlignment.Left => 22,
            TextAlignment.Right => 720 - total + 22,
            _ => ((720 - total) / 2) + 22,
        };
        Assert.Equal(expected, barcode.Bars.X);
    }

    [Fact]
    public void Pode_usar_o_codigo_do_produto_no_lugar_do_campo_proprio()
    {
        var element = Documents.Barcode(new RectMm(2, 2, 60, 15));
        element.BarcodeSource = BarcodeDataSource.ProductCode;
        var document = Documents.Simple(null, Documents.Shirt) with { LabelSize = new SizeMm(100, 40), Elements = [element] };
        var barcode = Engine.Layout.LayoutComposition(document, PrintResolution.Dpi203).Pages[0].Items.OfType<SceneBarcode>().Single();
        Assert.Equal("CAM-001", barcode.Symbol.Data);
    }

    [Fact]
    public void Valor_invalido_impede_a_impressao()
    {
        var (barcode, issues) = Layout(Documents.Barcode(new RectMm(2, 2, 60, 15), BarcodeSymbology.Ean13), "5901234123450");
        Assert.Null(barcode);
        Assert.Contains(issues, issue => issue.Code == "barcode.value" && issue.Severity == IssueSeverity.Error);
    }
}
