using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.UnitTests.Domain;

public sealed class PrintResolutionTests
{
    [Theory]
    [InlineData(1, 8)]
    [InlineData(50, 400)]
    [InlineData(108, 864)]
    [InlineData(0.125, 1)]
    [InlineData(0.06, 0)]
    [InlineData(0.07, 1)]
    public void Em_203_dpi_cada_milimetro_tem_8_pontos(double millimeters, int expectedDots) =>
        Assert.Equal(expectedDots, PrintResolution.Dpi203.ToDots(millimeters));

    [Theory]
    [InlineData(25.4, 300)]
    [InlineData(106, 1252)]
    [InlineData(1, 12)]
    public void Em_300_dpi_usa_a_densidade_real(double millimeters, int expectedDots) =>
        Assert.Equal(expectedDots, PrintResolution.Dpi300.ToDots(millimeters));

    [Theory]
    [InlineData(203)]
    [InlineData(300)]
    [InlineData(600)]
    public void Converter_ida_e_volta_erra_no_maximo_meio_ponto(int dpi)
    {
        var resolution = PrintResolution.FromDpi(dpi);
        var halfDot = 0.5 / resolution.DotsPerMillimeter;
        for (var millimeters = 0.1; millimeters < 120; millimeters += 0.37)
        {
            var roundTrip = resolution.ToMillimeters(resolution.ToDots(millimeters));
            Assert.InRange(Math.Abs(roundTrip - millimeters), 0, halfDot + 1e-9);
        }
    }

    [Fact]
    public void Pontos_tipograficos_mantem_o_tamanho_fisico_em_qualquer_resolucao()
    {
        // 72 pt = 1 polegada = 25,4 mm.
        Assert.Equal(203.2, PrintResolution.Dpi203.PointsToDots(72), 6);
        Assert.Equal(300, PrintResolution.Dpi300.PointsToDots(72), 6);
        Assert.Equal(12, PrintResolution.Dpi300.DotsToPoints(PrintResolution.Dpi300.PointsToDots(12)), 9);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(49)]
    [InlineData(4801)]
    public void Recusa_resolucoes_impossiveis(int dpi) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => PrintResolution.FromDpi(dpi));
}
