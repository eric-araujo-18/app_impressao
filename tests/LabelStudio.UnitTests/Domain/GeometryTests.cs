using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.UnitTests.Domain;

public sealed class GeometryTests
{
    private static readonly RectMm Label = new(0, 0, 50, 30);

    [Fact]
    public void FitInside_traz_o_elemento_de_volta_para_a_etiqueta()
    {
        Assert.Equal(new RectMm(30, 25, 20, 5), new RectMm(45, 28, 20, 5).FitInside(Label));
        Assert.Equal(new RectMm(0, 0, 20, 5), new RectMm(-10, -3, 20, 5).FitInside(Label));
    }

    [Fact]
    public void FitInside_reduz_o_que_e_maior_que_a_etiqueta() =>
        Assert.Equal(new RectMm(0, 0, 50, 30), new RectMm(5, 5, 80, 60).FitInside(Label));

    [Fact]
    public void Retangulos_encostados_nao_se_sobrepoem()
    {
        var first = new RectMm(0, 0, 10, 10);
        Assert.False(first.Intersects(new RectMm(10, 0, 10, 10)));
        Assert.True(first.Intersects(new RectMm(9.9, 0, 10, 10)));
    }

    [Fact]
    public void Margens_reduzem_a_area_util()
    {
        var area = new Margins(1, 2, 3, 4).GetContentArea(new SizeMm(50, 30));
        Assert.Equal(new RectMm(1, 2, 46, 24), area);
    }

    [Fact]
    public void Margens_maiores_que_a_etiqueta_resultam_em_area_vazia()
    {
        var area = Margins.Uniform(20).GetContentArea(new SizeMm(30, 30));
        Assert.Equal(0, area.Width);
        Assert.Equal(0, area.Height);
    }
}
