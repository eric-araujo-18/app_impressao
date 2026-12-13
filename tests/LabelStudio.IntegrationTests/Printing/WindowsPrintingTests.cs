using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Printing;
using LabelStudio.Application.Services;
using LabelStudio.Application.UseCases;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Printers.Generic;
using LabelStudio.Infrastructure.Printers.Windows;
using LabelStudio.IntegrationTests.Support;

namespace LabelStudio.IntegrationTests.Printing;

/// <summary>Spooler e driver do Windows reais, com a saída desviada para arquivos.</summary>
public sealed partial class WindowsPrintingTests : IAsyncLifetime
{
    private readonly AppFixture _app = new();

    private static CancellationToken Token => AppFixture.Token;

    private string OutputFile => Path.Combine(_app.BaseDirectory, "saida.pdf");

    public async ValueTask InitializeAsync() => await _app.Get<StartupUseCase>().ExecuteAsync(Token);

    public ValueTask DisposeAsync()
    {
        _app.Dispose();
        return ValueTask.CompletedTask;
    }

    private static PrinterConfiguration CreatePrinter() => new()
    {
        Name = "Arquivo",
        ProfileId = GenericPrinterModel.WindowsProfileId,
        ConnectionKind = PrinterConnectionKind.WindowsQueue,
        QueueName = PrintToFileQueue.Name,
        Language = PrinterLanguage.WindowsDriver,
        Dpi = 600,
    };

    [Fact]
    public async Task Lista_as_impressoras_instaladas()
    {
        PrintToFileQueue.SkipIfMissing();
        var queues = await _app.Get<IPrinterDiscovery>().FindQueuesAsync(Token);
        var queue = queues.Single(item => item.QueueName == PrintToFileQueue.Name);
        Assert.False(queue.IsKnownModel);
        Assert.NotEmpty(queue.DriverName);
    }

    [Fact]
    public async Task Consulta_a_situacao_da_fila()
    {
        PrintToFileQueue.SkipIfMissing();
        var status = await _app.Get<IPrinterDiscovery>().GetQueueStatusAsync(PrintToFileQueue.Name, Token);
        Assert.StartsWith("Fila do Windows", status.Description, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fila_inexistente_gera_mensagem_clara()
    {
        var printer = CreatePrinter();
        printer.QueueName = "Impressora que não existe";
        Assert.Null(_app.Get<IWindowsDriverPrinter>().GetInfo(printer.QueueName));
        var result = await _app.Get<IPrinterService>().RunUtilityAsync(printer, PrinterUtility.QueryStatus, Token);
        Assert.False(result.Succeeded);
        Assert.Contains("não foi encontrada", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Driver_imprime_cada_formulario_em_uma_pagina_do_tamanho_da_etiqueta()
    {
        PrintToFileQueue.SkipIfMissing();
        var document = new LabelDocument
        {
            Name = "Teste do driver",
            LabelSize = new SizeMm(50, 30),
            Composition = new CompositionSettings { Count = 2, SpacingMm = 2, ContentMode = ContentMode.Individual },
            Elements = [new LabelElement { Kind = ElementKind.ProductName, Bounds = new RectMm(2, 2, 46, 8), FontSizePt = 14 }],
            Contents =
            [
                new LabelContent { ProductName = "Primeiro" },
                new LabelContent { ProductName = "Segundo" },
                new LabelContent { ProductName = "Terceiro" },
            ],
        };
        var plan = _app.Get<IPrinterService>().CreatePlan(document, CreatePrinter(), new PrintOptions { Copies = 2 });
        Assert.True(plan.CanPrint, string.Join(" ", plan.Issues.Select(issue => issue.Message)));

        var driver = new WindowsDriverPrinter(_app.Get<ILabelRasterizer>());
        Assert.True(await Task.Run(() => driver.Print(plan, OutputFile, Token), Token) > 0);

        var pdf = Encoding.Latin1.GetString(await WaitForFileAsync(OutputFile));
        Assert.StartsWith("%PDF", pdf, StringComparison.Ordinal);

        // Três produtos em duas colunas: duas composições, duas cópias de cada uma.
        Assert.Equal(4, PageObject().Count(pdf));
    }

    [Fact]
    public async Task Dados_brutos_atravessam_o_spooler_ate_a_porta()
    {
        PrintToFileQueue.SkipIfMissing();

        // A porta desta fila virtual só entende pacotes XPS, que ela converte em PDF: se um único byte fosse alterado no
        // caminho, o pacote seria recusado. É o mesmo envio usado para ZPL, EPL e PPLA.
        var startedAt = DateTime.UtcNow;
        var jobId = await Task.Run(
            () => PrintSpooler.SendRaw(PrintToFileQueue.Name, "LabelStudio - teste", XpsPackage.CreateSinglePage(), OutputFile), Token);
        var result = await SpoolerJobMonitor.WaitAsync(PrintToFileQueue.Name, jobId, startedAt, Token);

        Assert.Equal(PrintOutcome.SpoolerCompleted, result.Outcome);
        var pdf = Encoding.Latin1.GetString(await WaitForFileAsync(OutputFile));
        Assert.StartsWith("%PDF", pdf, StringComparison.Ordinal);
        Assert.Equal(1, PageObject().Count(pdf));
    }

    [Fact]
    public async Task Trabalho_que_o_Windows_descarta_e_informado_como_falha()
    {
        PrintToFileQueue.SkipIfMissing();
        var data = Encoding.ASCII.GetBytes("^XA\r\n^FO10,10^GB100,2,2^FS\r\n^XZ\r\n");
        var startedAt = DateTime.UtcNow;
        var jobId = await Task.Run(() => PrintSpooler.SendRaw(PrintToFileQueue.Name, "LabelStudio - teste", data, OutputFile), Token);
        var result = await SpoolerJobMonitor.WaitAsync(PrintToFileQueue.Name, jobId, startedAt, Token);
        Assert.Equal(PrintOutcome.Failed, result.Outcome);
    }

    [Fact]
    public async Task Simulador_grava_imagens_e_comandos_identicos_aos_do_envio_real()
    {
        var template = (await _app.Get<ITemplateService>().GetAllAsync(Token)).Single(item => item.Name == "Etiqueta de preço");
        var document = template.ToDocument([new LabelContent { ProductName = "Café", Price = 18.9m, Barcode = "5901234123457" }]);
        var printer = (await _app.Get<IPrinterConfigurationService>().GetAllAsync(Token)).Single(item => item.IsSimulation);
        var service = _app.Get<IPrinterService>();
        var plan = service.CreatePlan(document, printer, PrintOptions.Default);

        var result = await service.PrintAsync(plan, Token);
        Assert.Equal(PrintOutcome.Simulated, result.Outcome);
        Assert.Contains("nada foi enviado", result.Message, StringComparison.Ordinal);
        Assert.Equal(service.GenerateCommands(plan)!.Data, await File.ReadAllBytesAsync(Path.Combine(result.Reference, "comandos.zpl"), Token));
        var expected = _app.Get<ILabelImageWriter>().WritePng(_app.Get<ILabelRasterizer>().Rasterize(plan.Scene.Pages[0]), plan.Scene.Resolution);
        Assert.Equal(expected, await File.ReadAllBytesAsync(Path.Combine(result.Reference, "etiqueta-001.png"), Token));
    }

    [Fact]
    public async Task Exporta_PNG_PDF_e_comandos()
    {
        var template = (await _app.Get<ITemplateService>().GetAllAsync(Token))[0];
        var document = template.ToDocument([new LabelContent { ProductName = "Café", Barcode = "CAFE01" }]);
        var printer = (await _app.Get<IPrinterConfigurationService>().GetAllAsync(Token))[0];
        var plan = _app.Get<IPrinterService>().CreatePlan(document, printer, PrintOptions.Default);
        var export = _app.Get<ExportLabelUseCase>();

        var png = Assert.Single(await export.SavePngAsync(plan, Path.Combine(_app.BaseDirectory, "etiqueta.png"), Token));
        await export.SavePdfAsync(plan, Path.Combine(_app.BaseDirectory, "etiqueta.pdf"), Token);
        Assert.True(await export.SaveCommandsAsync(plan, Path.Combine(_app.BaseDirectory, "etiqueta.zpl"), Token));
        Assert.True(new FileInfo(png).Length > 100);
        Assert.StartsWith("%PDF", await File.ReadAllTextAsync(Path.Combine(_app.BaseDirectory, "etiqueta.pdf"), Token), StringComparison.Ordinal);
    }

    [GeneratedRegex(@"/Type\s*/Page[^s]")]
    private static partial Regex PageObject();

    /// <summary>O spooler grava o arquivo em outro processo, pouco depois de aceitar o trabalho.</summary>
    private static async Task<byte[]> WaitForFileAsync(string path)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        var lastLength = -1L;
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(250, Token);
            var file = new FileInfo(path);
            if (!file.Exists || file.Length == 0 || file.Length != lastLength)
            {
                lastLength = file.Exists ? file.Length : -1;
                continue;
            }

            try
            {
                return await File.ReadAllBytesAsync(path, Token);
            }
            catch (IOException)
            {
                // Ainda em uso pelo spooler.
            }
        }

        Assert.Fail($"O spooler não gravou {Path.GetFileName(path)} em 30 segundos (último tamanho: {lastLength.ToString(CultureInfo.InvariantCulture)}).");
        return [];
    }
}
