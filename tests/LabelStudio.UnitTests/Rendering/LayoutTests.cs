using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Rendering;

/// <summary>Conversão do documento em milímetros para pontos inteiros da impressora.</summary>
public sealed class LayoutTests
{
    private static ScenePage Layout(LabelDocument document, PrintResolution? resolution = null) =>
        Engine.Layout.LayoutComposition(document, resolution ?? PrintResolution.Dpi203).Pages[0];

    private static LabelDocument WithFrame(RectMm bounds, CompositionSettings? composition = null, double stroke = 0.25) =>
        Documents.Simple(composition) with
        {
            Elements = [new LabelElement { Kind = ElementKind.Frame, Bounds = bounds, StrokeMm = stroke }],
        };

    [Fact]
    public void Pagina_tem_o_tamanho_fisico_da_composicao_em_pontos()
    {
        var page = Layout(Documents.Simple(new CompositionSettings { Count = 2, SpacingMm = 2 }));
        Assert.Equal((816, 240), (page.WidthDots, page.HeightDots));
        Assert.Equal(new SizeMm(102, 30), page.Size);
    }

    [Fact]
    public void Em_300_dpi_as_medidas_fisicas_sao_as_mesmas()
    {
        var page = Layout(Documents.Simple(), PrintResolution.Dpi300);
        Assert.Equal((591, 354), (page.WidthDots, page.HeightDots));
    }

    [Fact]
    public void Elemento_fica_na_posicao_exata()
    {
        var item = Assert.Single(Layout(WithFrame(new RectMm(2.5, 4, 20, 10))).Items);
        Assert.Equal(new DotRect(20, 32, 160, 80), item.Bounds);
        Assert.Equal(2, Assert.IsType<SceneFrame>(item).Thickness);
    }

    [Theory]
    [InlineData(LabelArrangement.SideBySide, 416, 0)]
    [InlineData(LabelArrangement.Stacked, 0, 256)]
    public void Segunda_etiqueta_e_deslocada_pelo_tamanho_mais_o_espaco(LabelArrangement arrangement, int expectedX, int expectedY)
    {
        var page = Layout(WithFrame(new RectMm(2, 2, 10, 5), new CompositionSettings { Count = 2, SpacingMm = 2, Arrangement = arrangement }));
        Assert.Equal(2, page.Items.Count);
        Assert.Equal(page.Items[0].Bounds.Offset(expectedX, expectedY), page.Items[1].Bounds);
    }

    [Fact]
    public void Tres_etiquetas_repetidas_sao_identicas_ponto_a_ponto()
    {
        var document = Documents.Simple(new CompositionSettings { Count = 3, SpacingMm = 2 }) with { LabelSize = new SizeMm(50, 30) };
        var bitmap = Engine.Render(document);
        var first = bitmap.Crop(new DotRect(0, 0, 400, 240));
        Assert.True(first.CountBlackDots() > 0);
        Assert.True(first.HasSameContent(bitmap.Crop(new DotRect(416, 0, 400, 240))));
        Assert.True(first.HasSameContent(bitmap.Crop(new DotRect(832, 0, 400, 240))));
    }

    [Fact]
    public void Produtos_diferentes_geram_etiquetas_diferentes()
    {
        var document = Documents.Simple(
            new CompositionSettings { Count = 3, SpacingMm = 2, ContentMode = ContentMode.Individual },
            Documents.Shirt,
            Documents.Pants,
            Documents.Shoes);
        var page = Layout(document);
        var names = page.Items.OfType<SceneText>().Where(text => text.ElementId == document.Elements[0].Id).Select(text => text.Lines[0].Text);
        Assert.Equal(["Camiseta básica", "Calça jeans", "Tênis casual"], names);
    }

    [Fact]
    public void Cada_etiqueta_sozinha_e_igual_a_da_composicao()
    {
        var composition = new CompositionSettings { Count = 2, SpacingMm = 2, ContentMode = ContentMode.Individual };
        var together = Engine.Render(Documents.Simple(composition, Documents.Shirt, Documents.Pants));
        Assert.True(Engine.Render(Documents.Simple(null, Documents.Shirt)).HasSameContent(together.Crop(new DotRect(0, 0, 400, 240))));
        Assert.True(Engine.Render(Documents.Simple(null, Documents.Pants)).HasSameContent(together.Crop(new DotRect(416, 0, 400, 240))));
    }

    [Fact]
    public void Posicao_sem_produto_fica_em_branco()
    {
        var document = Documents.Simple(new CompositionSettings { Count = 3, ContentMode = ContentMode.Individual }, Documents.Shirt);
        var page = Layout(document);
        Assert.Equal([0, null, null], page.Labels.Select(label => label.ContentIndex));
        Assert.All(page.Items, item => Assert.Equal(0, item.ContentIndex));
    }

    [Theory]
    [InlineData(LabelOrientation.Rotated90)]
    [InlineData(LabelOrientation.Rotated180)]
    [InlineData(LabelOrientation.Rotated270)]
    public void Girar_a_etiqueta_gira_a_imagem_sem_alterar_nenhum_ponto(LabelOrientation orientation)
    {
        var upright = Documents.Simple();
        var size = orientation == LabelOrientation.Rotated180 ? upright.LabelSize : upright.LabelSize.Swap();
        var rotated = Engine.Render(upright with { LabelSize = size, Orientation = orientation });
        Assert.True(Engine.Render(upright).Rotate(orientation).HasSameContent(rotated));
    }

    [Fact]
    public void Calibracao_desloca_todos_os_itens_igualmente()
    {
        var document = Documents.Simple();
        var original = Engine.Layout.LayoutForms(document, PrintResolution.Dpi203).Pages[0];
        var shifted = Engine.Layout.LayoutForms(document, PrintResolution.Dpi203, new DotOffset(8, -4)).Pages[0];
        Assert.Equal(original.Items.Select(item => item.Bounds.Offset(8, -4)), shifted.Items.Select(item => item.Bounds));
        Assert.Equal(original.WidthDots + 8, shifted.WidthDots);
    }

    [Fact]
    public void Campos_vazios_aparecem_no_editor_mas_nunca_na_impressao()
    {
        var document = Documents.Simple(null, LabelContent.Empty);
        var editor = Engine.Layout.LayoutComposition(document, PrintResolution.Dpi203, includePlaceholders: true).Pages[0];
        Assert.Equal(3, editor.Items.Count);
        Assert.Empty(editor.PrintableItems);
        Assert.Empty(Engine.Layout.LayoutForms(document, PrintResolution.Dpi203).Pages[0].Items);
        Assert.Equal(0, Engine.Rasterizer.Rasterize(editor).CountBlackDots());
    }

    [Fact]
    public void Elementos_ocultos_nao_sao_posicionados()
    {
        var document = Documents.Simple();
        document.Elements[1].IsVisible = false;
        Assert.DoesNotContain(Layout(document).Items, item => item.ElementId == document.Elements[1].Id);
    }
}
