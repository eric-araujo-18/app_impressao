using LabelStudio.Application.Printing;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Interfaces.Printing;

/// <summary>Converte a impressão planejada em comandos de uma linguagem.</summary>
public interface INativeLabelGenerator
{
    PrinterLanguage Language { get; }

    /// <summary>Limitações da linguagem que afetam esta impressão, verificadas antes do envio.</summary>
    IReadOnlyList<ValidationIssue> Check(PrintPlan plan);

    NativePrintJob Generate(PrintPlan plan);
}
