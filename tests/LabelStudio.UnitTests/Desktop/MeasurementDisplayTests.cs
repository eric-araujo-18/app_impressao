using LabelStudio.Desktop.Controls;
using LabelStudio.Desktop.Controls.Designer;
using LabelStudio.Desktop.Services;
using LabelStudio.Domain.Enums;

namespace LabelStudio.UnitTests.Desktop;

public sealed class MeasurementDisplayTests
{
    [Theory]
    [InlineData(LengthUnit.Millimeter, "50 × 30 mm")]
    [InlineData(LengthUnit.Centimeter, "5 × 3 cm")]
    [InlineData(LengthUnit.Inch, "1,969 × 1,181 pol")]
    public void Medidas_aparecem_na_unidade_escolhida(LengthUnit unit, string expected) =>
        Assert.Equal(expected, LengthUnits.FormatSize(50, 30, unit));

    [Theory]
    [InlineData(LengthUnit.Millimeter)]
    [InlineData(LengthUnit.Centimeter)]
    [InlineData(LengthUnit.Inch)]
    public void Conversao_de_ida_e_volta_preserva_a_medida(LengthUnit unit) =>
        Assert.Equal(33.3, LengthUnits.ToMillimeters(LengthUnits.FromMillimeters(33.3, unit), unit), 9);

    [Theory]
    [InlineData(LengthUnit.Millimeter)]
    [InlineData(LengthUnit.Centimeter)]
    [InlineData(LengthUnit.Inch)]
    public void Regua_nunca_amontoa_numeros_nem_divisoes(LengthUnit unit)
    {
        for (var scale = 0.5; scale < 60; scale *= 1.25)
        {
            var ruler = RulerScale.Choose(unit, scale);
            Assert.True(ruler.StepMm * scale >= 38, $"Números a {ruler.StepMm * scale:0.#} unidades com escala {scale:0.##}");
            Assert.True(ruler.Divisions == 1 || ruler.StepMm * scale / ruler.Divisions >= 4);
        }
    }

    [Fact]
    public void Regua_em_polegadas_tem_passos_em_polegadas()
    {
        var inches = RulerScale.Choose(LengthUnit.Inch, 8).StepMm / 25.4;
        Assert.Equal(0.25, inches, 9);
    }

    [Theory]
    [InlineData("Etiqueta 50/30: promoção?", "Etiqueta 50-30- promoção-")]
    [InlineData("  nome.  ", "nome")]
    [InlineData("...", "etiqueta")]
    public void Nome_sugerido_para_o_arquivo_e_aceito_pelo_Windows(string text, string expected) =>
        Assert.Equal(expected, FilePicker.ToFileName(text));
}
