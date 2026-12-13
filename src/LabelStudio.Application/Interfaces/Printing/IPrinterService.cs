using LabelStudio.Application.Printing;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Interfaces.Printing;

/// <summary>
/// Ponto único de impressão. As telas conhecem apenas este contrato: linguagem, conexão e modelo são resolvidos aqui dentro.
/// </summary>
public interface IPrinterService
{
    /// <summary>Resolução em que a impressora realmente trabalha, usada também pelo editor.</summary>
    PrintResolution GetResolution(PrinterConfiguration printer);

    /// <summary>Valida o documento contra a impressora e posiciona tudo na resolução dela, sem enviar nada.</summary>
    PrintPlan CreatePlan(LabelDocument document, PrinterConfiguration printer, PrintOptions options);

    /// <summary>Comandos que serão enviados; nulo quando a impressão usa o driver do Windows.</summary>
    NativePrintJob? GenerateCommands(PrintPlan plan);

    /// <summary>Envia a impressão e grava o resultado no histórico.</summary>
    Task<PrintResult> PrintAsync(PrintPlan plan, CancellationToken cancellationToken = default);

    /// <summary>Executa um recurso utilitário: avançar, calibrar o sensor ou consultar o status.</summary>
    Task<UtilityResult> RunUtilityAsync(
        PrinterConfiguration printer,
        PrinterUtility utility,
        CancellationToken cancellationToken = default);
}
