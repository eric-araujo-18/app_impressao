using LabelStudio.Barcode.Validators;

namespace LabelStudio.UnitTests.Barcodes;

public sealed class GtinCheckDigitTests
{
    // Exemplos publicados: GS1 (EAN-13 e UPC-A) e tabelas de referência de EAN-8.
    [Theory]
    [InlineData("629104150021", '3')]
    [InlineData("400638133393", '1')]
    [InlineData("590123412345", '7')]
    [InlineData("9638507", '4')]
    [InlineData("7351353", '7')]
    [InlineData("03600029145", '2')]
    public void Calcula_o_digito_verificador(string digits, char expected)
    {
        Assert.Equal(expected, GtinCheckDigit.Compute(digits));
        Assert.True(GtinCheckDigit.IsValid(digits + expected));
    }

    [Fact]
    public void Qualquer_troca_de_um_unico_numero_e_detectada()
    {
        const string Valid = "4006381333931";
        for (var position = 0; position < Valid.Length; position++)
        {
            for (var digit = '0'; digit <= '9'; digit++)
            {
                var changed = string.Concat(Valid.AsSpan(0, position), digit.ToString(), Valid.AsSpan(position + 1));
                Assert.Equal(changed == Valid, GtinCheckDigit.IsValid(changed));
            }
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("12A4")]
    public void Recusa_textos_que_nao_sao_numeros(string text) =>
        Assert.ThrowsAny<ArgumentException>(() => GtinCheckDigit.Compute(text));
}
