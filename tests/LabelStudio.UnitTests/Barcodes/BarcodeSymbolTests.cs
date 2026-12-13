using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Enums;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Barcodes;

/// <summary>Estrutura dos símbolos, conferida contra as especificações.</summary>
public sealed class BarcodeSymbolTests
{
    private static BarcodeSymbol Encode(BarcodeSymbology symbology, string value) => Engine.Barcodes.Encode(symbology, value).Symbol!;

    private static string ToBits(BarcodeSymbol symbol) => string.Concat(symbol.Modules.Select(module => module ? '1' : '0'));

    [Fact]
    public void EAN13_tem_95_modulos_e_as_tres_guardas()
    {
        var bits = ToBits(Encode(BarcodeSymbology.Ean13, "5901234123457"));
        Assert.Equal(95, bits.Length);
        Assert.StartsWith("101", bits, StringComparison.Ordinal);
        Assert.Equal("01010", bits.Substring(45, 5));
        Assert.EndsWith("101", bits, StringComparison.Ordinal);

        // Segundo algarismo (9) no conjunto L: 0001011, pois o primeiro algarismo 5 usa a paridade LGGLLG.
        Assert.Equal("0001011", bits.Substring(3, 7));
    }

    [Theory]
    [InlineData(BarcodeSymbology.Ean8, "96385074", 67)]
    [InlineData(BarcodeSymbology.UpcA, "036000291452", 95)]
    [InlineData(BarcodeSymbology.Code128, "AB", 57)]
    [InlineData(BarcodeSymbology.Code128, "123456", 68)]
    public void Largura_em_modulos_segue_a_especificacao(BarcodeSymbology symbology, string value, int expected) =>
        Assert.Equal(expected, Encode(symbology, value).Modules.Count);

    [Fact]
    public void CODE39_usa_proporcao_de_2_para_1()
    {
        // Cada caractere tem 3 elementos largos e 6 estreitos, mais o espaço entre caracteres: 3 × 2 + 6 + 1 = 13.
        var symbol = Encode(BarcodeSymbology.Code39, "AB1");
        Assert.Equal((5 * 13) - 1, symbol.Modules.Count);
        Assert.Equal([1, 2], symbol.GetBlackRuns().Select(run => run.Length).Distinct().Order());
    }

    [Theory]
    [InlineData(BarcodeSymbology.Code128, "AB", 10, 10)]
    [InlineData(BarcodeSymbology.Code39, "AB", 10, 10)]
    [InlineData(BarcodeSymbology.Ean13, "5901234123457", 11, 7)]
    [InlineData(BarcodeSymbology.Ean8, "96385074", 7, 7)]
    [InlineData(BarcodeSymbology.UpcA, "036000291452", 9, 9)]
    public void Reserva_as_zonas_de_silencio_exigidas(BarcodeSymbology symbology, string value, int left, int right)
    {
        var symbol = Encode(symbology, value);
        Assert.Equal((left, right), (symbol.LeftQuietModules, symbol.RightQuietModules));
        Assert.Equal(symbol.Modules.Count + left + right, symbol.TotalModules);
    }

    [Fact]
    public void CODE128_usa_o_conjunto_C_para_numeros_em_pares()
    {
        var codewords = Encode(BarcodeSymbology.Code128, "123456").Codewords;
        Assert.Equal([105, 12, 34, 56], codewords);
    }

    [Fact]
    public void CODE128_usa_o_conjunto_B_para_textos()
    {
        var codewords = Encode(BarcodeSymbology.Code128, "Ab1").Codewords;
        Assert.Equal([104, 'A' - ' ', 'b' - ' ', '1' - ' '], codewords);
    }
}
