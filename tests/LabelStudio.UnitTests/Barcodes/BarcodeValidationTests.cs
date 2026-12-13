using LabelStudio.Domain.Enums;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Barcodes;

public sealed class BarcodeValidationTests
{
    [Theory]
    [InlineData(BarcodeSymbology.Code128, "Abc-123/45")]
    [InlineData(BarcodeSymbology.Code39, "ABC-123 $/+%.")]
    [InlineData(BarcodeSymbology.Ean13, "4006381333931")]
    [InlineData(BarcodeSymbology.Ean8, "96385074")]
    [InlineData(BarcodeSymbology.UpcA, "036000291452")]
    public void Aceita_valores_corretos(BarcodeSymbology symbology, string value)
    {
        var validation = Engine.Barcodes.Validate(symbology, value);
        Assert.True(validation.IsValid, validation.Message);
        Assert.Equal(value, validation.NormalizedValue);
    }

    [Theory]
    [InlineData(BarcodeSymbology.Code128, "Ação")]
    [InlineData(BarcodeSymbology.Code39, "abc")]
    [InlineData(BarcodeSymbology.Code39, "A_B")]
    [InlineData(BarcodeSymbology.Ean13, "4006381333930")]
    [InlineData(BarcodeSymbology.Ean13, "40063813")]
    [InlineData(BarcodeSymbology.Ean13, "40063813339AB")]
    [InlineData(BarcodeSymbology.Ean8, "96385070")]
    [InlineData(BarcodeSymbology.UpcA, "036000291450")]
    [InlineData(BarcodeSymbology.Code128, "  ")]
    public void Recusa_valores_incorretos_com_explicacao(BarcodeSymbology symbology, string value)
    {
        var validation = Engine.Barcodes.Validate(symbology, value);
        Assert.False(validation.IsValid);
        Assert.NotEmpty(validation.Message);
        Assert.Null(Engine.Barcodes.Encode(symbology, value).Symbol);
    }

    [Theory]
    [InlineData(BarcodeSymbology.Ean13, "400638133393", "4006381333931")]
    [InlineData(BarcodeSymbology.Ean8, "9638507", "96385074")]
    [InlineData(BarcodeSymbology.UpcA, "03600029145", "036000291452")]
    public void Completa_o_digito_verificador_omitido(BarcodeSymbology symbology, string typed, string expected) =>
        Assert.Equal(expected, Engine.Barcodes.Encode(symbology, typed).Symbol!.Data);

    [Fact]
    public void Mensagem_informa_qual_deveria_ser_o_ultimo_numero() =>
        Assert.Contains("deveria ser 1", Engine.Barcodes.Validate(BarcodeSymbology.Ean13, "4006381333930").Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("4006381333931", BarcodeSymbology.Ean13)]
    [InlineData("4006381333930", BarcodeSymbology.Code128)]
    [InlineData("96385074", BarcodeSymbology.Code128)]
    [InlineData("CAM-001", BarcodeSymbology.Code128)]
    public void Escolha_automatica_usa_EAN13_somente_quando_o_numero_confere(string value, BarcodeSymbology expected) =>
        Assert.Equal(expected, Engine.Barcodes.Resolve(BarcodeSymbology.Automatic, value));
}
