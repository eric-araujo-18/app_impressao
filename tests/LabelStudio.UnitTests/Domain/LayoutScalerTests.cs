using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Domain;

public sealed class LayoutScalerTests
{
    private static readonly SizeMm Original = new(50, 30);
    private static readonly Margins OneMillimeter = Margins.Uniform(1);

    [Fact]
    public void Sem_margens_dobrar_a_etiqueta_dobra_posicoes_medidas_e_fontes()
    {
        var text = Documents.Text(ElementKind.Price, new RectMm(2, 8, 46, 8), 16);
        var scaled = Scale(text, Margins.Uniform(0), new SizeMm(100, 60));
        Assert.Equal(new RectMm(4, 16, 92, 16), scaled.Bounds);
        Assert.Equal(32, scaled.FontSizePt);
    }

    [Fact]
    public void Quem_ocupa_a_largura_entre_as_margens_continua_ocupando()
    {
        var margins = Margins.Uniform(2);
        var text = Documents.Text(ElementKind.ProductName, new RectMm(2, 2, 46, 5));
        var scaled = Scale(text, margins, new SizeMm(80, 40));
        Assert.Equal(2, scaled.XMm);
        Assert.Equal(2, scaled.YMm);
        Assert.Equal(78, scaled.Bounds.Right, 2);
    }

    [Theory]
    [InlineData(30, 50)]
    [InlineData(33, 22)]
    [InlineData(100, 15)]
    [InlineData(22, 60)]
    public void Textos_dentro_das_margens_continuam_dentro_delas(double width, double height)
    {
        LabelElement[] texts =
        [
            Documents.Text(ElementKind.ProductName, new RectMm(1, 1, 48, 6)),
            Documents.Text(ElementKind.Price, new RectMm(1.5, 8.5, 47, 9)),
            Documents.Text(ElementKind.Size, new RectMm(30, 20, 19, 9)),
        ];
        var size = new SizeMm(width, height);
        var area = OneMillimeter.GetContentArea(size);
        Assert.All(
            LayoutScaler.Scale(texts, Original, OneMillimeter, size, OneMillimeter),
            element => Assert.True(area.Contains(element.Bounds), $"{element.Kind} em {element.Bounds} fora de {area}"));
    }

    [Fact]
    public void Codigo_de_barras_usa_a_margem_para_nao_estreitar_alem_do_necessario()
    {
        var bounds = new RectMm(1.5, 18, 47, 10.5);
        var size = new SizeMm(30, 50);
        var barcode = Scale(Documents.Barcode(bounds), OneMillimeter, size);
        var text = Scale(Documents.Text(ElementKind.Price, bounds), OneMillimeter, size);
        Assert.Equal(28.2, barcode.WidthMm, 2);
        Assert.True(barcode.WidthMm > text.WidthMm);
        Assert.True(RectMm.FromSize(size).Contains(barcode.Bounds));
    }

    [Fact]
    public void Traco_muda_de_comprimento_e_mantem_a_espessura()
    {
        var line = new LabelElement { Kind = ElementKind.Line, Bounds = new RectMm(5, 10, 40, 0.5) };
        var scaled = Scale(line, Margins.Uniform(0), new SizeMm(100, 60));
        Assert.Equal(new RectMm(10, 20, 80, 0.5), scaled.Bounds);
    }

    [Fact]
    public void Fonte_acompanha_a_menor_escala_em_passos_de_meio_ponto()
    {
        var text = Documents.Text(ElementKind.Price, new RectMm(0, 0, 50, 30), 15);
        Assert.Equal(7.5, Scale(text, Margins.Uniform(0), new SizeMm(25, 60)).FontSizePt);
        Assert.Equal(11, Scale(text, Margins.Uniform(0), new SizeMm(100, 22)).FontSizePt);
    }

    [Fact]
    public void Margens_que_consomem_a_etiqueta_apenas_mantem_os_elementos_dentro_dela()
    {
        var text = Documents.Text(ElementKind.Price, new RectMm(2, 8, 46, 8), 16);
        var size = new SizeMm(20, 10);
        var scaled = LayoutScaler.Scale([text], Original, OneMillimeter, size, Margins.Uniform(10))[0];
        Assert.True(RectMm.FromSize(size).Contains(scaled.Bounds));
        Assert.Equal(16, scaled.FontSizePt);
    }

    [Fact]
    public void Os_elementos_originais_nao_sao_modificados()
    {
        var text = Documents.Text(ElementKind.Price, new RectMm(2, 8, 46, 8), 16);
        var scaled = Scale(text, OneMillimeter, new SizeMm(100, 60));
        Assert.NotSame(text, scaled);
        Assert.Equal(text.Id, scaled.Id);
        Assert.Equal(new RectMm(2, 8, 46, 8), text.Bounds);
        Assert.Equal(16, text.FontSizePt);
    }

    private static LabelElement Scale(LabelElement element, Margins margins, SizeMm size) =>
        LayoutScaler.Scale([element], Original, margins, size, margins)[0];
}
