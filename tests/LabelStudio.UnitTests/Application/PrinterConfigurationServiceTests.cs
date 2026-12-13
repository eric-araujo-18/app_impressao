using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Infrastructure.Printers;
using LabelStudio.Infrastructure.Printers.Elgin;
using LabelStudio.Infrastructure.Printers.Generic;
using LabelStudio.UnitTests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace LabelStudio.UnitTests.Application;

public sealed class PrinterConfigurationServiceTests
{
    private readonly FakeDiscovery _discovery = new();
    private readonly FakeWindowsDriver _driver = new();
    private readonly PrinterConfigurationService _service;

    public PrinterConfigurationServiceTests()
    {
        _service = new PrinterConfigurationService(
            new InMemoryPrinters(),
            new PrinterModelCatalog([new ElginL42ProFull()]),
            _discovery,
            _driver,
            TimeProvider.System,
            NullLogger<PrinterConfigurationService>.Instance);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static DiscoveredPrinter CreateElginQueue() =>
        new("ELGIN L42PRO FULL", "ELGIN L42PRO FULL", "USB001", false, false, ElginL42ProFull.ProfileId, true);

    private static PrinterConfiguration CreateNamed(string name) => new()
    {
        Name = name,
        ProfileId = ElginL42ProFull.ProfileId,
        ConnectionKind = PrinterConnectionKind.Simulation,
    };

    [Fact]
    public async Task Sem_impressora_termica_comeca_com_o_simulador_como_padrao()
    {
        Assert.Null(await _service.EnsureInitialPrintersAsync(Token));
        var printer = Assert.Single(await _service.GetAllAsync(Token));
        Assert.True(printer.IsSimulation);
        Assert.True(printer.IsDefault);
    }

    [Fact]
    public async Task Elgin_instalada_no_Windows_e_configurada_automaticamente()
    {
        _discovery.Queues.Add(CreateElginQueue());
        var detected = await _service.EnsureInitialPrintersAsync(Token);
        Assert.NotNull(detected);
        Assert.Equal(PrinterLanguage.Zpl, detected.Language);
        Assert.Equal("ELGIN L42PRO FULL", detected.QueueName);
        Assert.Equal(detected.Id, (await _service.GetDefaultAsync(Token))!.Id);
        Assert.Equal(2, (await _service.GetAllAsync(Token)).Count);
    }

    [Fact]
    public async Task Configuracao_inicial_acontece_uma_unica_vez()
    {
        await _service.EnsureInitialPrintersAsync(Token);
        _discovery.Queues.Add(CreateElginQueue());
        Assert.Null(await _service.EnsureInitialPrintersAsync(Token));
        Assert.Single(await _service.GetAllAsync(Token));
    }

    [Fact]
    public async Task Falha_na_deteccao_nao_impede_o_inicio()
    {
        _discovery.Failure = new PrinterCommunicationException("Spooler parado.");
        Assert.Null(await _service.EnsureInitialPrintersAsync(Token));
        Assert.Single(await _service.GetAllAsync(Token));
    }

    [Theory]
    [InlineData(300, 300)]
    [InlineData(203, 203)]
    [InlineData(600, 203)]
    public void Resolucao_do_driver_e_usada_quando_o_modelo_a_possui(int driverDpi, int expectedDpi)
    {
        _driver.Info = new WindowsDriverInfo(driverDpi, 108);
        Assert.Equal(expectedDpi, _service.CreateFromQueue(CreateElginQueue()).Dpi);
    }

    [Fact]
    public void Fila_desconhecida_usa_o_driver_do_Windows()
    {
        _driver.Info = new WindowsDriverInfo(600, 200);
        var queue = new DiscoveredPrinter("Escritório", "Driver qualquer", "USB002", true, false, GenericPrinterModel.WindowsProfileId, false);
        var printer = _service.CreateFromQueue(queue);
        Assert.Equal(PrinterLanguage.WindowsDriver, printer.Language);
        Assert.Equal(600, printer.Dpi);
    }

    [Fact]
    public async Task Nomes_repetidos_sao_recusados()
    {
        Assert.True((await _service.SaveAsync(CreateNamed("Caixa"), Token)).Succeeded);
        var result = await _service.SaveAsync(CreateNamed(" caixa "), Token);
        Assert.False(result.Succeeded);
        Assert.Contains("Já existe", result.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Excluir_a_padrao_escolhe_outra()
    {
        var first = (await _service.SaveAsync(CreateNamed("Primeira"), Token)).Value!;
        var second = (await _service.SaveAsync(CreateNamed("Segunda"), Token)).Value!;
        Assert.Equal(first.Id, (await _service.GetDefaultAsync(Token))!.Id);

        await _service.DeleteAsync(first.Id, Token);
        var remaining = await _service.GetDefaultAsync(Token);
        Assert.Equal(second.Id, remaining!.Id);
        Assert.True(remaining.IsDefault);
    }

    [Fact]
    public async Task So_existe_uma_impressora_padrao()
    {
        await _service.SaveAsync(CreateNamed("Primeira"), Token);
        var second = (await _service.SaveAsync(CreateNamed("Segunda"), Token)).Value!;
        await _service.SetDefaultAsync(second.Id, Token);
        Assert.Equal("Segunda", Assert.Single(await _service.GetAllAsync(Token), printer => printer.IsDefault).Name);
    }
}
