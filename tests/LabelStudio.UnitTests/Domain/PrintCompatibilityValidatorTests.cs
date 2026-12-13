using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Printers.Elgin;
using LabelStudio.Infrastructure.Printers.Generic;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Domain;

/// <summary>Limites físicos da Elgin L42 Pro Full, conforme a ficha técnica e o manual.</summary>
public sealed class PrintCompatibilityValidatorTests
{
    private static readonly ElginL42ProFull Elgin = new();

    private static PrinterConfiguration CreatePrinter(int dpi = 203) => new() { ProfileId = ElginL42ProFull.ProfileId, Dpi = dpi };

    private static IReadOnlyList<ValidationIssue> Validate(double width, double height, int count, double spacing = 2, int dpi = 203)
    {
        var document = Documents.Simple(new CompositionSettings { Count = count, SpacingMm = spacing }) with { LabelSize = new SizeMm(width, height) };
        return PrintCompatibilityValidator.Validate(document, Elgin.Profile, CreatePrinter(dpi));
    }

    [Theory]
    [InlineData(50, 2)]
    [InlineData(33, 3)]
    [InlineData(108, 1)]
    public void Aceita_composicoes_que_cabem_em_108_mm(double width, int count) => Assert.Empty(Validate(width, 30, count));

    [Fact]
    public void Nao_presume_que_tres_etiquetas_cabem_e_sugere_a_quantidade_possivel()
    {
        var issue = Assert.Single(Validate(50, 30, count: 3));
        Assert.Equal("fit.width", issue.Code);
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Contains("154 mm", issue.Message, StringComparison.Ordinal);
        Assert.Contains("108 mm", issue.Message, StringComparison.Ordinal);
        Assert.Contains("no máximo 2 etiquetas", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Sugere_empilhar_quando_so_uma_etiqueta_cabe_na_largura()
    {
        var issue = Assert.Single(Validate(60, 40, count: 2));
        Assert.Contains("uma abaixo da outra", issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void O_espaco_entre_etiquetas_conta_na_largura()
    {
        Assert.Empty(Validate(53, 30, count: 2, spacing: 2));
        Assert.NotEmpty(Validate(53, 30, count: 2, spacing: 2.5));
    }

    [Fact]
    public void Com_a_cabeca_de_300_dpi_a_largura_util_e_de_106_mm()
    {
        Assert.Empty(Validate(106, 30, count: 1, dpi: 300));
        Assert.Contains(Validate(107, 30, count: 1, dpi: 300), issue => issue.Code == "fit.width");
    }

    [Theory]
    [InlineData(7.5, "fit.height.minimum")]
    [InlineData(2001, "fit.height.maximum")]
    public void Recusa_alturas_fora_da_faixa_do_fabricante(double height, string expectedCode) =>
        Assert.Contains(Validate(50, height, count: 1), issue => issue.Code == expectedCode && issue.Severity == IssueSeverity.Error);

    [Fact]
    public void Em_300_dpi_o_comprimento_maximo_e_menor() =>
        Assert.Contains(Validate(50, 1600, count: 1, dpi: 300), issue => issue.Code == "fit.height.maximum");

    [Fact]
    public void Papel_mais_estreito_que_o_minimo_gera_aviso() =>
        Assert.Contains(Validate(15, 30, count: 1), issue => issue.Code == "fit.media.minimum" && issue.Severity == IssueSeverity.Warning);

    [Fact]
    public void Empilhar_tres_etiquetas_cabe_na_largura_de_uma()
    {
        var document = Documents.Simple(new CompositionSettings { Count = 3, SpacingMm = 3, Arrangement = LabelArrangement.Stacked }) with
        {
            LabelSize = new SizeMm(100, 50),
        };
        Assert.Empty(PrintCompatibilityValidator.Validate(document, Elgin.Profile, CreatePrinter()));
    }

    [Theory]
    [InlineData(6, null, null, "printer.speed")]
    [InlineData(null, 31, null, "printer.darkness")]
    [InlineData(null, null, 600, "printer.resolution")]
    public void Recusa_ajustes_que_o_modelo_nao_possui(int? speed, int? darkness, int? dpi, string expectedCode)
    {
        var printer = CreatePrinter(dpi ?? 203);
        printer.SpeedIps = speed;
        printer.Darkness = darkness;
        Assert.Contains(PrintCompatibilityValidator.ValidateConfiguration(Elgin.Profile, printer), issue => issue.Code == expectedCode);
    }

    [Fact]
    public void Peel_Off_exige_etiquetas_entre_30_e_200_mm()
    {
        var printer = CreatePrinter();
        printer.PostPrint = PostPrintAction.PeelOff;
        var document = Documents.Simple() with { LabelSize = new SizeMm(50, 25) };
        Assert.Contains(PrintCompatibilityValidator.Validate(document, Elgin.Profile, printer), issue => issue.Code == "fit.height.peeloff");
    }

    [Fact]
    public void Perfil_generico_usa_a_largura_informada_pelo_usuario()
    {
        var profile = GenericPrinterModel.CreateAll().Single(model => model.Profile.Id == "zpl-generic").Profile;
        var printer = new PrinterConfiguration { ProfileId = profile.Id, Language = PrinterLanguage.Zpl, PrintableWidthOverrideMm = 48 };
        Assert.Contains(PrintCompatibilityValidator.Validate(Documents.Simple(), profile, printer), issue => issue.Code == "fit.width");

        printer.PrintableWidthOverrideMm = 104;
        Assert.Empty(PrintCompatibilityValidator.Validate(Documents.Simple(), profile, printer));
    }
}
