using System.Text;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Printing;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Printing;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace LabelStudio.Application.Services;

/// <inheritdoc cref="IPrinterService"/>
public sealed class PrinterService(
    IPrinterModelCatalog catalog,
    ILabelLayoutEngine layoutEngine,
    IEnumerable<INativeLabelGenerator> generators,
    IEnumerable<IPrintTransport> transports,
    IWindowsDriverPrinter windowsDriver,
    IPrintSimulator simulator,
    IPrinterDiscovery discovery,
    IPrintHistoryService history,
    ILogger<PrinterService> logger) : IPrinterService
{
    /// <summary>Acima disso o ganho não é visível e a imagem ficaria grande demais; usa-se uma fração inteira da resolução.</summary>
    private const int MaxLayoutDpi = 1200;

    private static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(3);

    private readonly Dictionary<PrinterLanguage, INativeLabelGenerator> _generators =
        generators.ToDictionary(generator => generator.Language);

    private readonly Dictionary<PrinterConnectionKind, IPrintTransport> _transports =
        transports.ToDictionary(transport => transport.Kind);

    public PrintResolution GetResolution(PrinterConfiguration printer)
    {
        ArgumentNullException.ThrowIfNull(printer);
        return ToLayoutResolution(printer.Dpi);
    }

    public PrintPlan CreatePlan(LabelDocument document, PrinterConfiguration printer, PrintOptions options)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(printer);
        ArgumentNullException.ThrowIfNull(options);

        var profile = catalog.Get(printer.ProfileId).Profile;
        var settings = PrintJobSettings.Create(printer, document, options);
        var resolution = GetResolution(printer);
        var issues = new List<ValidationIssue>();
        if (options.Copies is < 1 or > PrintOptions.MaxCopies)
        {
            issues.Add(ValidationIssue.Error("print.copies", $"A quantidade de cópias deve ficar entre 1 e {PrintOptions.MaxCopies}."));
        }

        if (printer is { Language: PrinterLanguage.WindowsDriver, IsSimulation: false })
        {
            resolution = InspectDriver(document, printer, resolution, issues);
        }

        var documentIssues = LabelDocumentValidator.Validate(document);
        issues.AddRange(documentIssues);
        var scene = new LabelScene(resolution, [], []);
        if (!documentIssues.HasErrors())
        {
            var effectivePrinter = printer.Clone();
            effectivePrinter.SpeedIps = settings.SpeedIps;
            effectivePrinter.Darkness = settings.Darkness;
            issues.AddRange(PrintCompatibilityValidator.Validate(document, profile, effectivePrinter));

            var offset = new DotOffset(resolution.ToDots(printer.OffsetXMm), resolution.ToDots(printer.OffsetYMm));
            scene = layoutEngine.LayoutForms(document, resolution, offset);
            issues.AddRange(scene.Issues);
            AddClippingIssue(scene, issues);
        }

        var plan = new PrintPlan
        {
            Document = document,
            Printer = printer,
            Profile = profile,
            Settings = settings,
            Scene = scene,
            Issues = issues,
        };
        return scene.Pages.Count > 0 && _generators.TryGetValue(printer.Language, out var generator)
            ? plan with { Issues = [.. issues, .. generator.Check(plan)] }
            : plan;
    }

    public NativePrintJob? GenerateCommands(PrintPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.Scene.Pages.Count > 0 && _generators.TryGetValue(plan.Printer.Language, out var generator)
            ? generator.Generate(plan)
            : null;
    }

    public async Task<PrintResult> PrintAsync(PrintPlan plan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!plan.CanPrint)
        {
            var reason = plan.Issues.First(issue => issue.Severity == IssueSeverity.Error).Message;
            return new PrintResult(PrintOutcome.Failed, reason);
        }

        PrintResult result;
        try
        {
            result = await SendAsync(plan, cancellationToken);
        }
        catch (PrinterCommunicationException exception)
        {
            logger.LogError(exception, "Falha de comunicação com a impressora {Printer}.", plan.Printer.Name);
            result = new PrintResult(PrintOutcome.Failed, exception.Message);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Falha inesperada ao imprimir em {Printer}.", plan.Printer.Name);
            result = new PrintResult(PrintOutcome.Failed, "Não foi possível enviar a impressão. Os detalhes foram gravados no registro do aplicativo.");
        }

        await RecordAsync(plan, result);
        return result;
    }

    public async Task<UtilityResult> RunUtilityAsync(
        PrinterConfiguration printer,
        PrinterUtility utility,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(printer);
        var model = catalog.Get(printer.ProfileId);
        if (printer.IsSimulation)
        {
            return new UtilityResult(false, "Esta é uma impressora simulada: nenhum comando foi enviado. " + model.GetManualInstructions(utility));
        }

        if (utility == PrinterUtility.QueryStatus && printer.ConnectionKind == PrinterConnectionKind.WindowsQueue)
        {
            return await QueryQueueAsync(printer, model, cancellationToken);
        }

        if (!_transports.TryGetValue(printer.ConnectionKind, out var transport))
        {
            return new UtilityResult(false, model.GetManualInstructions(utility));
        }

        var command = model.GetUtilityCommand(utility, printer.Language);
        if (command is null || (command.ExpectsReply && !transport.CanReceive))
        {
            return new UtilityResult(false, model.GetManualInstructions(utility));
        }

        try
        {
            if (!command.ExpectsReply)
            {
                var sent = await transport.SendAsync(printer, "LabelStudio - comando", command.Data, cancellationToken);
                return new UtilityResult(sent.Succeeded, sent.Succeeded ? command.Notes : sent.Message);
            }

            var reply = await transport.QueryAsync(printer, command.Data, StatusTimeout, cancellationToken);
            if (reply.Length == 0)
            {
                return new UtilityResult(false, "A impressora não respondeu à consulta. " + model.GetManualInstructions(utility));
            }

            var status = model.ParseStatus(reply);
            return new UtilityResult(status.IsRecognized, status.Description, status);
        }
        catch (PrinterCommunicationException exception)
        {
            logger.LogError(exception, "Falha ao executar {Utility} em {Printer}.", utility, printer.Name);
            return new UtilityResult(false, exception.Message);
        }
    }

    private static PrintResolution ToLayoutResolution(int dpi)
    {
        var divisor = (int)Math.Ceiling(dpi / (double)MaxLayoutDpi);
        return PrintResolution.FromDpi(dpi / Math.Max(1, divisor));
    }

    private static void AddClippingIssue(LabelScene scene, List<ValidationIssue> issues)
    {
        var isClipped = scene.Pages.Any(page => page.PrintableItems.Any(item => !page.Area.Contains(item.Bounds)));
        if (isClipped)
        {
            issues.Add(ValidationIssue.Warning(
                "print.clipped",
                "A calibração da impressora empurra parte da etiqueta para fora da área imprimível. Aumente as margens ou revise a calibração."));
        }
    }

    private PrintResolution InspectDriver(
        LabelDocument document,
        PrinterConfiguration printer,
        PrintResolution configured,
        List<ValidationIssue> issues)
    {
        var info = windowsDriver.GetInfo(printer.QueueName);
        if (info is null)
        {
            issues.Add(ValidationIssue.Error(
                "print.queue.missing",
                $"A impressora \"{printer.QueueName}\" não foi encontrada no Windows. Confira se ela está instalada."));
            return configured;
        }

        var width = CompositionGeometry.GetCompositionSize(document).Width;
        if (info.PrintableWidthMm is { } printable && width > printable + 0.5)
        {
            issues.Add(ValidationIssue.Warning(
                "print.driver.page",
                $"O papel configurado no driver tem {MeasurementText.Mm(printable)} de largura útil e a impressão ocupa {MeasurementText.Mm(width)}. Ajuste o papel nas preferências do driver."));
        }

        return ToLayoutResolution(info.Dpi);
    }

    private async Task<UtilityResult> QueryQueueAsync(PrinterConfiguration printer, IPrinterModel model, CancellationToken cancellationToken)
    {
        try
        {
            var status = await discovery.GetQueueStatusAsync(printer.QueueName, cancellationToken);
            return new UtilityResult(true, $"{status.Description} {model.GetManualInstructions(PrinterUtility.QueryStatus)}", status);
        }
        catch (PrinterCommunicationException exception)
        {
            logger.LogError(exception, "Falha ao consultar a fila de {Printer}.", printer.Name);
            return new UtilityResult(false, exception.Message);
        }
    }

    private async Task<PrintResult> SendAsync(PrintPlan plan, CancellationToken cancellationToken)
    {
        var job = GenerateCommands(plan);
        if (plan.Printer.IsSimulation)
        {
            return await simulator.SimulateAsync(plan, job, cancellationToken);
        }

        if (plan.Printer.Language == PrinterLanguage.WindowsDriver)
        {
            return await windowsDriver.PrintAsync(plan, cancellationToken);
        }

        if (job is null || !_transports.TryGetValue(plan.Printer.ConnectionKind, out var transport))
        {
            return new PrintResult(PrintOutcome.Failed, "A configuração desta impressora não permite imprimir. Revise a linguagem e a conexão.");
        }

        var result = await transport.SendAsync(plan.Printer, CreateJobName(plan), job.Data, cancellationToken);
        return result.Succeeded && plan.Printer.QueryStatusAfterPrint && transport.CanReceive
            ? await ConfirmAsync(plan, transport, result, cancellationToken)
            : result;
    }

    private async Task<PrintResult> ConfirmAsync(
        PrintPlan plan,
        IPrintTransport transport,
        PrintResult sent,
        CancellationToken cancellationToken)
    {
        var model = catalog.Get(plan.Printer.ProfileId);
        if (model.GetUtilityCommand(PrinterUtility.QueryStatus, plan.Printer.Language) is not { } command)
        {
            return sent;
        }

        try
        {
            var reply = await transport.QueryAsync(plan.Printer, command.Data, StatusTimeout, cancellationToken);
            var status = reply.Length == 0 ? null : model.ParseStatus(reply);
            return status switch
            {
                { IsRecognized: true, HasProblem: false } => sent with
                {
                    Outcome = PrintOutcome.DeviceConfirmed,
                    Message = "Dados enviados e a impressora respondeu sem informar erros. Confira a etiqueta impressa.",
                },
                { IsRecognized: true } => sent with { Message = $"Dados enviados, mas a impressora informou: {status.Description}" },
                _ => sent with { Message = sent.Message + " A impressora não respondeu à consulta de status." },
            };
        }
        catch (PrinterCommunicationException exception)
        {
            // Os dados já foram entregues: a falha da consulta não transforma o envio em erro.
            logger.LogWarning(exception, "A consulta de status após a impressão falhou em {Printer}.", plan.Printer.Name);
            return sent;
        }
    }

    private async Task RecordAsync(PrintPlan plan, PrintResult result)
    {
        try
        {
            await history.RecordAsync(plan, result, CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "O envio foi concluído, mas não pôde ser gravado no histórico.");
        }
    }

    /// <summary>Nome do trabalho na fila do Windows, sem caracteres que alguns drivers recusam.</summary>
    private static string CreateJobName(PrintPlan plan)
    {
        var name = new StringBuilder("LabelStudio");
        if (!string.IsNullOrWhiteSpace(plan.Document.Name))
        {
            name.Append(" - ").Append(plan.Document.Name);
        }

        return name.Length > 60 ? name.ToString(0, 60) : name.ToString();
    }
}
