using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.UnitTests.Domain;

/// <summary>Alinhamento, distribuição, encaixe e calibração.</summary>
public sealed class ElementPositioningTests
{
    private static readonly RectMm[] Boxes = [new(5, 1, 10, 4), new(20, 10, 6, 2), new(30, 20, 8, 6)];
    private static readonly RectMm Area = new(2, 2, 46, 26);

    [Theory]
    [InlineData(AlignmentEdge.Left, 2, 2, 2)]
    [InlineData(AlignmentEdge.HorizontalCenter, 20, 22, 21)]
    [InlineData(AlignmentEdge.Right, 38, 42, 40)]
    public void Alinha_na_horizontal_sem_mudar_a_posicao_vertical(AlignmentEdge edge, double first, double second, double third)
    {
        var aligned = ElementArranger.Align(Boxes, edge, Area);
        Assert.Equal([first, second, third], aligned.Select(box => box.X));
        Assert.Equal(Boxes.Select(box => box.Y), aligned.Select(box => box.Y));
    }

    [Theory]
    [InlineData(AlignmentEdge.Top, 2, 2, 2)]
    [InlineData(AlignmentEdge.VerticalCenter, 13, 14, 12)]
    [InlineData(AlignmentEdge.Bottom, 24, 26, 22)]
    public void Alinha_na_vertical_sem_mudar_a_posicao_horizontal(AlignmentEdge edge, double first, double second, double third)
    {
        var aligned = ElementArranger.Align(Boxes, edge, Area);
        Assert.Equal([first, second, third], aligned.Select(box => box.Y));
        Assert.Equal(Boxes.Select(box => box.X), aligned.Select(box => box.X));
    }

    [Fact]
    public void Distribui_com_espacos_iguais_ocupando_toda_a_area()
    {
        var distributed = ElementArranger.Distribute(Boxes, DistributionAxis.Horizontal, Area);
        Assert.Equal(Area.X, distributed[0].X, 9);
        Assert.Equal(Area.Right, distributed[2].Right, 9);
        Assert.Equal(distributed[1].X - distributed[0].Right, distributed[2].X - distributed[1].Right, 9);
    }

    [Fact]
    public void Distribuir_respeita_a_ordem_visual_e_devolve_na_ordem_recebida()
    {
        RectMm[] reversed = [Boxes[2], Boxes[0], Boxes[1]];
        var distributed = ElementArranger.Distribute(reversed, DistributionAxis.Vertical, Area);
        Assert.True(distributed[1].Y < distributed[2].Y);
        Assert.True(distributed[2].Y < distributed[0].Y);
        Assert.Equal(reversed.Select(box => box.Height), distributed.Select(box => box.Height));
    }

    [Fact]
    public void Encaixa_na_margem_mais_proxima_e_informa_a_linha_guia()
    {
        var result = SnapCalculator.Snap(new RectMm(1.9, 12, 10, 4), new SizeMm(50, 30), Margins.Uniform(1.5), [], 0.6);
        Assert.Equal(1.5, result.Box.X, 9);
        Assert.Equal(1.5, result.GuideX);
        Assert.Null(result.GuideY);
    }

    [Fact]
    public void Encaixa_no_centro_da_etiqueta()
    {
        var result = SnapCalculator.Snap(new RectMm(19.8, 12.7, 10, 4), new SizeMm(50, 30), Margins.Uniform(1.5), [], 0.6);
        Assert.Equal(25, result.Box.CenterX, 9);
        Assert.Equal(15, result.Box.CenterY, 9);
    }

    [Fact]
    public void Nao_encaixa_fora_da_distancia_limite()
    {
        var box = new RectMm(7, 8, 10, 4);
        var result = SnapCalculator.Snap(box, new SizeMm(50, 30), Margins.Uniform(1.5), [], 0.5);
        Assert.Equal(box, result.Box);
    }

    [Fact]
    public void Calibracao_compensa_a_diferenca_medida_na_etiqueta_de_teste()
    {
        // A moldura deveria sair a 2 mm; saiu a 3 mm da esquerda e a 1,5 mm do topo.
        var offset = CalibrationCalculator.Calculate(default, 3, 1.5);
        Assert.Equal(new CalibrationOffset(-1, 0.5), offset);
    }

    [Fact]
    public void Calibracao_correta_permanece_inalterada()
    {
        var current = new CalibrationOffset(0.75, -0.25);
        Assert.Equal(current, CalibrationCalculator.Calculate(current, 2, 2));
    }
}
