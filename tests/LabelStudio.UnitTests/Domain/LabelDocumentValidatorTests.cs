using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Domain;

public sealed class LabelDocumentValidatorTests
{
    [Fact]
    public void Documento_correto_nao_tem_problemas() => Assert.Empty(LabelDocumentValidator.Validate(Documents.Simple()));

    [Theory]
    [InlineData(4.9, 30, "label.width")]
    [InlineData(301, 30, "label.width")]
    [InlineData(50, 4, "label.height")]
    [InlineData(50, 2301, "label.height")]
    [InlineData(double.NaN, 30, "label.width")]
    [InlineData(50, double.PositiveInfinity, "label.height")]
    public void Recusa_dimensoes_fora_dos_limites(double width, double height, string expectedCode)
    {
        var issues = LabelDocumentValidator.Validate(Documents.Simple() with { LabelSize = new SizeMm(width, height) });
        Assert.Contains(issues, issue => issue.Code == expectedCode && issue.Severity == IssueSeverity.Error);
    }

    [Fact]
    public void Recusa_margens_negativas_ou_que_ocupam_toda_a_etiqueta()
    {
        var negative = Documents.Simple() with { Margins = new Margins(-1, 1, 1, 1) };
        var excessive = Documents.Simple() with { Margins = Margins.Uniform(15) };
        Assert.Contains(LabelDocumentValidator.Validate(negative), issue => issue.Code == "label.margins.negative");
        Assert.Contains(LabelDocumentValidator.Validate(excessive), issue => issue.Code == "label.margins.area");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void Aceita_apenas_uma_duas_ou_tres_etiquetas(int count)
    {
        var issues = LabelDocumentValidator.Validate(Documents.Simple(new CompositionSettings { Count = count }));
        Assert.Contains(issues, issue => issue.Code == "composition.count");
    }

    [Fact]
    public void Elemento_fora_da_etiqueta_impede_a_impressao()
    {
        var document = Documents.Simple() with { Elements = [Documents.Text(ElementKind.ProductName, new RectMm(40, 2, 20, 5))] };
        var issue = Assert.Single(LabelDocumentValidator.Validate(document));
        Assert.Equal("element.outside", issue.Code);
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Equal(document.Elements[0].Id, issue.ElementId);
    }

    [Fact]
    public void Elemento_sobre_a_margem_gera_apenas_um_aviso()
    {
        var document = Documents.Simple() with { Elements = [Documents.Text(ElementKind.ProductName, new RectMm(0.5, 2, 20, 5))] };
        var issue = Assert.Single(LabelDocumentValidator.Validate(document));
        Assert.Equal("element.margin", issue.Code);
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
    }

    [Fact]
    public void Molduras_podem_ocupar_a_margem()
    {
        var frame = new LabelElement { Kind = ElementKind.Frame, Bounds = new RectMm(0.25, 0.25, 49.5, 29.5) };
        Assert.Empty(LabelDocumentValidator.Validate(Documents.Simple() with { Elements = [frame] }));
    }

    [Fact]
    public void Etiqueta_sem_campos_visiveis_e_recusada()
    {
        var hidden = Documents.Text(ElementKind.Price, new RectMm(2, 2, 20, 5));
        hidden.IsVisible = false;
        var issues = LabelDocumentValidator.Validate(Documents.Simple() with { Elements = [hidden] });
        Assert.Contains(issues, issue => issue.Code == "elements.none");
    }

    [Fact]
    public void Avisa_quando_algo_cobre_o_codigo_de_barras()
    {
        var barcode = Documents.Barcode(new RectMm(5, 10, 40, 12));
        var text = Documents.Text(ElementKind.Price, new RectMm(5, 8, 20, 5));
        var issues = LabelDocumentValidator.Validate(Documents.Simple() with { Elements = [barcode, text] });
        Assert.Contains(issues, issue => issue.Code == "barcode.overlap" && issue.ElementId == barcode.Id);
    }

    [Fact]
    public void Moldura_em_volta_do_codigo_nao_e_sobreposicao()
    {
        var barcode = Documents.Barcode(new RectMm(5, 10, 40, 12));
        var frame = new LabelElement { Kind = ElementKind.Frame, Bounds = new RectMm(3, 8, 44, 16), StrokeMm = 0.5 };
        var issues = LabelDocumentValidator.Validate(Documents.Simple() with { Elements = [frame, barcode] });
        Assert.DoesNotContain(issues, issue => issue.Code == "barcode.overlap");
    }

    [Fact]
    public void Na_etiqueta_girada_os_limites_seguem_o_sentido_de_leitura()
    {
        // Etiqueta física de 30 × 50 mm lida deitada: o conteúdo dispõe de 50 mm de largura.
        var document = Documents.Simple() with { LabelSize = new SizeMm(30, 50), Orientation = LabelOrientation.Rotated90 };
        Assert.Equal(new SizeMm(50, 30), document.DesignSize);
        Assert.Empty(LabelDocumentValidator.Validate(document));
    }
}
