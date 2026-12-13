using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Domain;

public sealed class CompositionGeometryTests
{
    [Fact]
    public void Uma_etiqueta_ocupa_o_proprio_tamanho()
    {
        var layout = CompositionGeometry.GetComposition(Documents.Simple());
        Assert.Equal(new SizeMm(50, 30), layout.Size);
        Assert.Equal(new RectMm(0, 0, 50, 30), Assert.Single(layout.Labels).Bounds);
    }

    [Theory]
    [InlineData(2, 102)]
    [InlineData(3, 154)]
    public void Lado_a_lado_soma_larguras_e_espacos(int count, double expectedWidth)
    {
        var document = Documents.Simple(new CompositionSettings { Count = count, SpacingMm = 2 });
        var layout = CompositionGeometry.GetComposition(document);

        Assert.Equal(new SizeMm(expectedWidth, 30), layout.Size);
        Assert.Equal(Enumerable.Range(0, count).Select(slot => slot * 52d), layout.Labels.Select(label => label.Bounds.X));
        Assert.All(layout.Labels, label => Assert.Equal(0, label.Bounds.Y));
    }

    [Theory]
    [InlineData(2, 63)]
    [InlineData(3, 96)]
    public void Empilhadas_somam_alturas_e_espacos(int count, double expectedHeight)
    {
        var document = Documents.Simple(new CompositionSettings { Count = count, SpacingMm = 3, Arrangement = LabelArrangement.Stacked });
        var layout = CompositionGeometry.GetComposition(document);

        Assert.Equal(new SizeMm(50, expectedHeight), layout.Size);
        Assert.Equal(Enumerable.Range(0, count).Select(slot => slot * 33d), layout.Labels.Select(label => label.Bounds.Y));
    }

    [Fact]
    public void Margem_lateral_do_rolo_desloca_todas_as_etiquetas()
    {
        var document = Documents.Simple(new CompositionSettings { Count = 2, SpacingMm = 2, SideMarginMm = 1.5 });
        var layout = CompositionGeometry.GetComposition(document);

        Assert.Equal(103.5, layout.Size.Width);
        Assert.Equal([1.5, 53.5], layout.Labels.Select(label => label.Bounds.X));
    }

    [Fact]
    public void Repetidas_usam_o_mesmo_conteudo_em_todas_as_posicoes()
    {
        var document = Documents.Simple(new CompositionSettings { Count = 3, ContentMode = ContentMode.Repeat }, Documents.Shirt, Documents.Pants);
        Assert.Equal(1, CompositionGeometry.CountCompositions(document));
        Assert.All(CompositionGeometry.GetComposition(document).Labels, label => Assert.Equal(0, label.ContentIndex));
        Assert.Equal(3, document.LabelsPerCopy);
    }

    [Fact]
    public void Produtos_diferentes_preenchem_as_posicoes_em_ordem()
    {
        var document = Documents.Simple(
            new CompositionSettings { Count = 3, ContentMode = ContentMode.Individual },
            Documents.Shirt,
            Documents.Pants,
            Documents.Shoes);
        Assert.Equal([0, 1, 2], CompositionGeometry.GetComposition(document).Labels.Select(label => label.ContentIndex));
    }

    [Fact]
    public void Produtos_alem_da_composicao_geram_novas_composicoes_e_a_ultima_pode_ficar_incompleta()
    {
        var document = Documents.Simple(
            new CompositionSettings { Count = 2, ContentMode = ContentMode.Individual },
            Documents.Shirt,
            Documents.Pants,
            Documents.Shoes);

        Assert.Equal(2, CompositionGeometry.CountCompositions(document));
        Assert.Equal([2, null], CompositionGeometry.GetComposition(document, 1).Labels.Select(label => label.ContentIndex));
        Assert.Equal(3, document.LabelsPerCopy);
    }

    [Fact]
    public void Etiquetas_empilhadas_em_adesivos_separados_viram_um_formulario_cada()
    {
        var document = Documents.Simple(
            new CompositionSettings
            {
                Count = 3,
                SpacingMm = 3,
                Arrangement = LabelArrangement.Stacked,
                StackedFeed = StackedFeed.OneFormPerLabel,
                ContentMode = ContentMode.Individual,
            },
            Documents.Shirt,
            Documents.Pants);

        var forms = CompositionGeometry.GetForms(document);

        // A terceira posição está vazia: não se gasta uma etiqueta em branco.
        Assert.Equal(2, forms.Count);
        Assert.All(forms, form => Assert.Equal(new SizeMm(50, 30), form.Size));
        Assert.All(forms, form => Assert.Equal(0, Assert.Single(form.Labels).Bounds.Y));
    }

    [Fact]
    public void Empilhadas_no_mesmo_formulario_sao_enviadas_juntas()
    {
        var document = Documents.Simple(new CompositionSettings
        {
            Count = 2,
            SpacingMm = 3,
            Arrangement = LabelArrangement.Stacked,
            StackedFeed = StackedFeed.SingleForm,
        });
        var form = Assert.Single(CompositionGeometry.GetForms(document));
        Assert.Equal(new SizeMm(50, 63), form.Size);
        Assert.Equal(2, form.Labels.Count);
    }
}
