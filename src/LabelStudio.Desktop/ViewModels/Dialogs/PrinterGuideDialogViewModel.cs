using LabelStudio.Application.Printing;

namespace LabelStudio.Desktop.ViewModels.Dialogs;

/// <summary>Guia rápido do modelo de impressora: botões, luzes e problemas comuns.</summary>
public sealed class PrinterGuideDialogViewModel(string modelName, PrinterGuide guide) : DialogViewModel<bool>
{
    public override string Title => $"Guia da {modelName}";

    public override double Width => 820;

    public override bool IsTall => true;

    public PrinterGuide Guide => guide;
}
