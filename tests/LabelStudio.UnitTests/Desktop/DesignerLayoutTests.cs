using LabelStudio.Desktop.Controls.Designer;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Desktop;

public sealed class DesignerLayoutTests
{
    private static readonly CompositionSettings TwoColumns = new() { Count = 2, Arrangement = LabelArrangement.SideBySide, SpacingMm = 2 };

    [Theory]
    [InlineData(LabelOrientation.Normal)]
    [InlineData(LabelOrientation.Rotated90)]
    [InlineData(LabelOrientation.Rotated180)]
    [InlineData(LabelOrientation.Rotated270)]
    public void Ao_editar_cada_etiqueta_aparece_no_sentido_de_leitura(LabelOrientation orientation)
    {
        var document = Documents.Simple(TwoColumns) with { Orientation = orientation };
        var layout = DesignerLayout.Create(document, 0, isUpright: true);
        Assert.Equal(2, layout.Labels.Count);
        Assert.All(layout.Labels, label =>
        {
            Assert.Equal(document.DesignSize.Width, label.Bounds.Width, 6);
            Assert.Equal(document.DesignSize.Height, label.Bounds.Height, 6);
            Assert.True(RectMm.FromSize(layout.Size).Contains(label.Bounds));
        });
    }

    [Theory]
    [InlineData(LabelOrientation.Normal)]
    [InlineData(LabelOrientation.Rotated90)]
    [InlineData(LabelOrientation.Rotated180)]
    [InlineData(LabelOrientation.Rotated270)]
    public void O_papel_inteiro_ocupa_a_tela_inteira(LabelOrientation orientation)
    {
        var layout = DesignerLayout.Create(Documents.Simple(TwoColumns) with { Orientation = orientation }, 0, isUpright: true);
        Assert.Equal(RectMm.FromSize(layout.Size), layout.ToView(RectMm.FromSize(layout.PageSize)));
    }

    [Fact]
    public void Girada_a_90_graus_a_borda_esquerda_do_papel_fica_embaixo()
    {
        var layout = DesignerLayout.Create(Documents.Simple(TwoColumns) with { Orientation = LabelOrientation.Rotated90 }, 0, isUpright: true);
        Assert.True(layout.Labels[0].Bounds.Y > layout.Labels[1].Bounds.Bottom);
        Assert.Equal(layout.Labels[0].Bounds.X, layout.Labels[1].Bounds.X);
    }

    [Fact]
    public void No_resultado_o_papel_aparece_como_sai_da_impressora()
    {
        var layout = DesignerLayout.Create(Documents.Simple(TwoColumns) with { Orientation = LabelOrientation.Rotated90 }, 0, isUpright: false);
        Assert.Equal(new SizeMm(102, 30), layout.Size);
        Assert.Equal(new RectMm(0, 0, 50, 30), layout.Labels[0].Bounds);
        Assert.Equal(new RectMm(52, 0, 50, 30), layout.Labels[1].Bounds);
    }

    [Fact]
    public void Posicao_sem_etiqueta_fica_em_branco()
    {
        var composition = TwoColumns with { ContentMode = ContentMode.Individual };
        var document = Documents.Simple(composition, Documents.Shirt, Documents.Pants, Documents.Shoes);
        var last = DesignerLayout.Create(document, 1, isUpright: true);
        Assert.Equal(2, last.Labels[0].ContentIndex);
        Assert.Null(last.Labels[1].ContentIndex);
    }
}
