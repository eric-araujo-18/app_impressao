using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Application.Scenes;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Printers;
using LabelStudio.Infrastructure.Printers.Elgin;
using LabelStudio.Infrastructure.Printers.Epl;
using LabelStudio.Infrastructure.Printers.Ppla;
using LabelStudio.Infrastructure.Printers.Zpl;
using Microsoft.Extensions.Logging.Abstractions;

namespace LabelStudio.UnitTests.Support;

/// <summary>Serviço de impressão real, com conexões falsas no lugar do equipamento.</summary>
internal sealed class PrintingFixture
{
    public PrintingFixture()
    {
        INativeLabelGenerator[] generators =
        [
            new ZplLabelGenerator(Engine.Rasterizer),
            new PplaLabelGenerator(),
            new EplLabelGenerator(Engine.Rasterizer, EplDialect.Epl2),
            new EplLabelGenerator(Engine.Rasterizer, EplDialect.Pplb),
        ];
        Service = new PrinterService(
            Catalog,
            Engine.Layout,
            generators,
            [Queue, Network],
            Driver,
            Simulator,
            Discovery,
            History,
            NullLogger<PrinterService>.Instance);
    }

    public PrinterModelCatalog Catalog { get; } = new([new ElginL42ProFull()]);

    public FakeTransport Queue { get; } = new(PrinterConnectionKind.WindowsQueue);

    public FakeTransport Network { get; } = new(PrinterConnectionKind.Tcp, canReceive: true);

    public FakeWindowsDriver Driver { get; } = new();

    public FakeSimulator Simulator { get; } = new();

    public FakeDiscovery Discovery { get; } = new();

    public FakeHistory History { get; } = new();

    public PrinterService Service { get; }

    public static PrinterConfiguration CreateElgin(PrinterLanguage language = PrinterLanguage.Zpl, int dpi = 203) => new()
    {
        Name = "Elgin do caixa",
        ProfileId = ElginL42ProFull.ProfileId,
        ConnectionKind = PrinterConnectionKind.WindowsQueue,
        QueueName = "ELGIN L42PRO FULL",
        Language = language,
        Dpi = dpi,
    };

    public PrintPlan Plan(LabelDocument document, PrinterConfiguration? printer = null, int copies = 1) =>
        Service.CreatePlan(document, printer ?? CreateElgin(), new PrintOptions { Copies = copies });

    /// <summary>Imagens que a visualização de impressão mostra, na ordem dos formulários.</summary>
    public static IReadOnlyList<MonochromeBitmap> RenderPreview(PrintPlan plan) =>
        [.. plan.Scene.Pages.Select(Engine.Rasterizer.Rasterize)];
}
