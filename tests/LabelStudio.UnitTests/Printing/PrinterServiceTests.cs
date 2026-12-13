using System.Text;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Printing;

/// <summary>Regras do envio: validação, resultado honesto, histórico e tratamento de falhas.</summary>
public sealed class PrinterServiceTests
{
    private readonly PrintingFixture _printing = new();

    private static PrinterConfiguration CreateNetworkPrinter(bool queryStatus)
    {
        var printer = PrintingFixture.CreateElgin();
        printer.ConnectionKind = PrinterConnectionKind.Tcp;
        printer.Host = "192.168.0.50";
        printer.QueryStatusAfterPrint = queryStatus;
        return printer;
    }

    [Fact]
    public async Task Envio_bem_sucedido_e_registrado_sem_afirmar_que_a_etiqueta_saiu()
    {
        var result = await _printing.Service.PrintAsync(_printing.Plan(Documents.Simple()), TestContext.Current.CancellationToken);
        Assert.Equal(PrintOutcome.SentToDevice, result.Outcome);
        Assert.Single(_printing.Queue.Sent);
        Assert.Same(result, Assert.Single(_printing.History.Recorded).Result);
    }

    [Fact]
    public async Task Com_erros_nada_e_enviado()
    {
        var document = Documents.Simple(new CompositionSettings { Count = 3 });
        var plan = _printing.Plan(document);
        Assert.False(plan.CanPrint);

        var result = await _printing.Service.PrintAsync(plan, TestContext.Current.CancellationToken);
        Assert.Equal(PrintOutcome.Failed, result.Outcome);
        Assert.Contains("108 mm", result.Message, StringComparison.Ordinal);
        Assert.Empty(_printing.Queue.Sent);
        Assert.Empty(_printing.History.Recorded);
    }

    [Fact]
    public async Task Falha_de_comunicacao_vira_mensagem_simples_e_fica_no_historico()
    {
        _printing.Queue.Failure = new PrinterCommunicationException("A impressora está desligada.");
        var result = await _printing.Service.PrintAsync(_printing.Plan(Documents.Simple()), TestContext.Current.CancellationToken);
        Assert.Equal(PrintOutcome.Failed, result.Outcome);
        Assert.Equal("A impressora está desligada.", result.Message);
        Assert.Equal(PrintOutcome.Failed, Assert.Single(_printing.History.Recorded).Result.Outcome);
    }

    [Fact]
    public async Task Erro_inesperado_nao_mostra_detalhes_tecnicos()
    {
        _printing.Queue.Failure = new InvalidOperationException("Object reference not set");
        var result = await _printing.Service.PrintAsync(_printing.Plan(Documents.Simple()), TestContext.Current.CancellationToken);
        Assert.Equal(PrintOutcome.Failed, result.Outcome);
        Assert.DoesNotContain("Object reference", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Falha_ao_gravar_o_historico_nao_transforma_o_envio_em_erro()
    {
        _printing.History.Failure = new IOException("Disco cheio");
        var result = await _printing.Service.PrintAsync(_printing.Plan(Documents.Simple()), TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task Simulador_recebe_o_mesmo_trabalho_e_nada_vai_para_a_impressora()
    {
        var printer = PrintingFixture.CreateElgin();
        printer.ConnectionKind = PrinterConnectionKind.Simulation;
        var plan = _printing.Plan(Documents.Simple(), printer);
        var result = await _printing.Service.PrintAsync(plan, TestContext.Current.CancellationToken);

        Assert.Equal(PrintOutcome.Simulated, result.Outcome);
        Assert.Empty(_printing.Queue.Sent);
        var simulated = Assert.Single(_printing.Simulator.Simulated);
        Assert.Same(plan, simulated.Plan);
        Assert.Equal(_printing.Service.GenerateCommands(plan)!.Data, simulated.Job!.Data);
    }

    [Fact]
    public async Task Driver_do_Windows_recebe_o_documento_na_resolucao_dele()
    {
        _printing.Driver.Info = new WindowsDriverInfo(600, 210);
        var printer = PrintingFixture.CreateElgin(PrinterLanguage.WindowsDriver);
        var plan = _printing.Plan(Documents.Simple(), printer);
        var result = await _printing.Service.PrintAsync(plan, TestContext.Current.CancellationToken);

        Assert.Equal(PrintOutcome.SpoolerCompleted, result.Outcome);
        Assert.Equal(600, Assert.Single(_printing.Driver.Printed).Scene.Resolution.Dpi);
        Assert.Null(_printing.Service.GenerateCommands(plan));
    }

    [Fact]
    public void Driver_com_resolucao_muito_alta_usa_uma_fracao_inteira_dela()
    {
        _printing.Driver.Info = new WindowsDriverInfo(2400, 210);
        var plan = _printing.Plan(Documents.Simple(), PrintingFixture.CreateElgin(PrinterLanguage.WindowsDriver));
        Assert.Equal(1200, plan.Scene.Resolution.Dpi);
    }

    [Fact]
    public void Fila_removida_do_Windows_impede_a_impressao()
    {
        _printing.Driver.Info = null;
        var plan = _printing.Plan(Documents.Simple(), PrintingFixture.CreateElgin(PrinterLanguage.WindowsDriver));
        Assert.Contains(plan.Issues, issue => issue.Code == "print.queue.missing");
        Assert.False(plan.CanPrint);
    }

    [Theory]
    [InlineData("NNNNNNNN", PrintOutcome.DeviceConfirmed)]
    [InlineData("NYNNNNNN", PrintOutcome.SentToDevice)]
    [InlineData("", PrintOutcome.SentToDevice)]
    [InlineData("????????", PrintOutcome.SentToDevice)]
    public async Task So_ha_confirmacao_quando_a_impressora_responde_sem_problemas(string reply, PrintOutcome expected)
    {
        _printing.Network.Reply = Encoding.ASCII.GetBytes(reply);
        var plan = _printing.Plan(Documents.Simple(), CreateNetworkPrinter(queryStatus: true));
        var result = await _printing.Service.PrintAsync(plan, TestContext.Current.CancellationToken);
        Assert.Equal(expected, result.Outcome);
        Assert.Single(_printing.Network.Queries);
    }

    [Fact]
    public async Task Consulta_apos_imprimir_so_ocorre_quando_o_usuario_ativa()
    {
        var plan = _printing.Plan(Documents.Simple(), CreateNetworkPrinter(queryStatus: false));
        await _printing.Service.PrintAsync(plan, TestContext.Current.CancellationToken);
        Assert.Empty(_printing.Network.Queries);
    }

    [Fact]
    public async Task Falha_na_consulta_mantem_o_resultado_do_envio()
    {
        _printing.Network.QueryFailure = new PrinterCommunicationException("Sem resposta.");
        var plan = _printing.Plan(Documents.Simple(), CreateNetworkPrinter(queryStatus: true));
        var result = await _printing.Service.PrintAsync(plan, TestContext.Current.CancellationToken);
        Assert.Equal(PrintOutcome.SentToDevice, result.Outcome);
    }

    [Fact]
    public void Ajustes_do_modelo_e_do_momento_tem_prioridade_sobre_os_da_impressora()
    {
        var printer = PrintingFixture.CreateElgin();
        printer.SpeedIps = 2;
        printer.Darkness = 10;
        var plan = _printing.Service.CreatePlan(Documents.Simple(), printer, new() { SpeedIps = 4 });
        Assert.Equal((4, 10), (plan.Settings.SpeedIps, plan.Settings.Darkness));
    }

    [Fact]
    public void Ajuste_do_momento_fora_da_faixa_e_recusado() =>
        Assert.False(_printing.Service.CreatePlan(Documents.Simple(), PrintingFixture.CreateElgin(), new() { Darkness = 31 }).CanPrint);

    [Theory]
    [InlineData(0)]
    [InlineData(10_000)]
    public void Quantidade_de_copias_tem_limites(int copies) => Assert.False(_printing.Plan(Documents.Simple(), copies: copies).CanPrint);

    [Fact]
    public void Calibracao_que_corta_a_etiqueta_gera_aviso()
    {
        var printer = PrintingFixture.CreateElgin();
        printer.OffsetXMm = -5;
        var plan = _printing.Plan(Documents.Simple(), printer);
        Assert.Contains(plan.Issues, issue => issue.Code == "print.clipped" && issue.Severity == IssueSeverity.Warning);
        Assert.True(plan.CanPrint);
    }

    [Fact]
    public async Task Utilitarios_usam_o_comando_do_modelo()
    {
        var result = await _printing.Service.RunUtilityAsync(
            PrintingFixture.CreateElgin(), PrinterUtility.FeedLabel, TestContext.Current.CancellationToken);
        Assert.True(result.Succeeded);
        Assert.Equal([2, 70, 13, 13], Assert.Single(_printing.Queue.Sent));
    }

    [Fact]
    public async Task Simulador_nao_envia_utilitarios()
    {
        var printer = PrintingFixture.CreateElgin();
        printer.ConnectionKind = PrinterConnectionKind.Simulation;
        var result = await _printing.Service.RunUtilityAsync(printer, PrinterUtility.CalibrateSensor, TestContext.Current.CancellationToken);
        Assert.False(result.Succeeded);
        Assert.Contains("simulada", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Status_pela_fila_mostra_o_que_o_Windows_informa()
    {
        var result = await _printing.Service.RunUtilityAsync(
            PrintingFixture.CreateElgin(), PrinterUtility.QueryStatus, TestContext.Current.CancellationToken);
        Assert.StartsWith("Fila do Windows", result.Message, StringComparison.Ordinal);
        Assert.Empty(_printing.Queue.Sent);
    }
}
