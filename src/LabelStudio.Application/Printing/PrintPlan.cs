using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Printing;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Printing;

/// <summary>
/// Impressão pronta para ser conferida e enviada. A visualização de impressão e o envio usam este mesmo objeto,
/// portanto o que é mostrado é exatamente o que é transmitido.
/// </summary>
public sealed record PrintPlan
{
    public required LabelDocument Document { get; init; }

    public required PrinterConfiguration Printer { get; init; }

    public required PrinterProfile Profile { get; init; }

    public required PrintJobSettings Settings { get; init; }

    /// <summary>Formulários físicos, na ordem de envio, já com a calibração aplicada.</summary>
    public required LabelScene Scene { get; init; }

    /// <summary>Todos os problemas: documento, limites físicos da impressora e layout.</summary>
    public required IReadOnlyList<ValidationIssue> Issues { get; init; }

    public bool CanPrint => !Issues.HasErrors();

    public int TotalLabels => Document.LabelsPerCopy * Settings.Copies;
}

/// <summary>Resultado de um envio. Nunca afirma que a etiqueta saiu no papel.</summary>
/// <param name="Outcome">Até onde os dados comprovadamente chegaram.</param>
/// <param name="Message">Explicação para o usuário.</param>
/// <param name="Reference">Número do trabalho ou pasta da simulação.</param>
public sealed record PrintResult(Domain.Enums.PrintOutcome Outcome, string Message, string Reference = "")
{
    public bool Succeeded => Outcome != Domain.Enums.PrintOutcome.Failed;
}
