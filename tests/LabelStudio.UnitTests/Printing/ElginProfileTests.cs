using System.Text;
using LabelStudio.Domain.Enums;
using LabelStudio.Infrastructure.Printers;
using LabelStudio.Infrastructure.Printers.Elgin;
using LabelStudio.Infrastructure.Printers.Generic;

namespace LabelStudio.UnitTests.Printing;

public sealed class ElginProfileTests
{
    private static readonly ElginL42ProFull Elgin = new();
    private static readonly PrinterModelCatalog Catalog = new([Elgin]);

    [Fact]
    public void Limites_seguem_a_ficha_tecnica()
    {
        var profile = Elgin.Profile;
        Assert.Equal(108, profile.FindResolution(203)!.PrintableWidthMm);
        Assert.Equal(106, profile.FindResolution(300)!.PrintableWidthMm);
        Assert.Equal((20, 111), (profile.MediaWidthMm.Minimum, profile.MediaWidthMm.Maximum));
        Assert.Equal((8, 2000), (profile.LabelHeightMm.Minimum, profile.LabelHeightMm.Maximum));
        Assert.Equal(4, profile.SpeedsIps.Max());
        Assert.True(profile.Darkness!.Contains(30));
        Assert.Equal(PrinterLanguage.Zpl, profile.PreferredLanguage.Language);
    }

    [Theory]
    [InlineData("ELGIN L42PRO FULL", "")]
    [InlineData("Impressora do caixa", "ELGIN L42 Pro Full")]
    [InlineData("elgin_l42-pro", "")]
    public void Reconhece_a_impressora_pelo_nome_da_fila_ou_do_driver(string queue, string driver) =>
        Assert.Equal(ElginL42ProFull.ProfileId, Catalog.Recognize(queue, driver)?.Profile.Id);

    [Theory]
    [InlineData("Microsoft Print to PDF", "Microsoft Print To PDF")]
    [InlineData("EPSON L3250", "EPSON L3250 Series")]
    [InlineData("ELGIN i9", "ELGIN i9(USB)")]
    public void Nao_confunde_outras_impressoras(string queue, string driver) => Assert.Null(Catalog.Recognize(queue, driver));

    [Fact]
    public void Modelo_desconhecido_cai_no_perfil_generico_do_Windows() =>
        Assert.Equal(GenericPrinterModel.WindowsProfileId, Catalog.Get("modelo-removido").Profile.Id);

    [Fact]
    public void Comandos_utilitarios_sao_os_documentados()
    {
        // Biblioteca da Elgin: avanço <STX>F com dois CR e status <SOH>A.
        Assert.Equal([2, 70, 13, 13], Elgin.GetUtilityCommand(PrinterUtility.FeedLabel, PrinterLanguage.Zpl)!.Data);
        var status = Elgin.GetUtilityCommand(PrinterUtility.QueryStatus, PrinterLanguage.Zpl)!;
        Assert.Equal([1, 65], status.Data);
        Assert.True(status.ExpectsReply);
        Assert.Equal(EvidenceLevel.VendorDocumentation, status.Evidence);
    }

    [Fact]
    public void Calibracao_sem_comando_documentado_orienta_o_uso_do_painel()
    {
        Assert.Null(Elgin.GetUtilityCommand(PrinterUtility.CalibrateSensor, PrinterLanguage.Ppla));
        Assert.Contains("FEED", Elgin.GetManualInstructions(PrinterUtility.CalibrateSensor), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("NNNNNNNN", false, "pronta")]
    [InlineData("NYNNNNNN", true, "sem etiquetas")]
    [InlineData("NNYNNNNN", true, "sem ribbon")]
    [InlineData("NNNNNYNN", true, "em pausa")]
    [InlineData("YNNYYNNN", false, "imprimindo")]
    public void Interpreta_a_resposta_de_status(string reply, bool hasProblem, string expectedText)
    {
        var status = Elgin.ParseStatus(Encoding.ASCII.GetBytes(reply));
        Assert.True(status.IsRecognized);
        Assert.Equal(hasProblem, status.HasProblem);
        Assert.Contains(expectedText, status.Description, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("OK")]
    [InlineData("NNNN?NNN")]
    public void Resposta_fora_do_formato_nao_e_interpretada(string reply) =>
        Assert.False(Elgin.ParseStatus(Encoding.ASCII.GetBytes(reply)).IsRecognized);
}
