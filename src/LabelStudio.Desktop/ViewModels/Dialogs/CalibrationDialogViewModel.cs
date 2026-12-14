using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.ViewModels.Dialogs;

/// <summary>
/// Assistente de calibração: imprime a etiqueta de teste, recebe as duas distâncias medidas com a régua e calcula a correção.
/// </summary>
public sealed partial class CalibrationDialogViewModel : DialogViewModel<CalibrationOffset?>
{
    private readonly CalibrationOffset _current;
    private readonly Func<SizeMm, Task> _printTest;

    /// <param name="current">Calibração em vigor, com a qual a etiqueta de teste é impressa.</param>
    /// <param name="labelSize">Tamanho inicial da etiqueta de teste.</param>
    /// <param name="printTest">Mostra e imprime a etiqueta de teste.</param>
    public CalibrationDialogViewModel(CalibrationOffset current, SizeMm labelSize, Func<SizeMm, Task> printTest)
    {
        _current = current;
        _printTest = printTest;
        LabelWidth = labelSize.Width;
        LabelHeight = labelSize.Height;
    }

    public override string Title => "Assistente de calibração";

    public override double Width => 620;

    public override ICommand AcceptCommand => ApplyCommand;

    [ObservableProperty]
    public partial double? LabelWidth { get; set; }

    [ObservableProperty]
    public partial double? LabelHeight { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CorrectionText), nameof(IsOverLimit))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    public partial double? MeasuredLeft { get; set; } = CalibrationCalculator.FrameDistanceMm;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CorrectionText), nameof(IsOverLimit))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    public partial double? MeasuredTop { get; set; } = CalibrationCalculator.FrameDistanceMm;

    /// <summary>Explica em palavras o que será corrigido em relação ao que acabou de ser impresso.</summary>
    public string CorrectionText
    {
        get
        {
            if (IsOverLimit)
            {
                return $"A diferença é grande demais para um ajuste fino (máximo de {MeasurementText.Mm(PrinterConfiguration.MaxOffsetMm)}). "
                    + "Confira o tamanho da etiqueta, a posição do rolo e a calibração do sensor.";
            }

            var (horizontal, vertical) = Correction;
            List<string> moves = [];
            if (horizontal != 0)
            {
                moves.Add($"{MeasurementText.Mm(Math.Abs(horizontal))} para a {(horizontal > 0 ? "direita" : "esquerda")}");
            }

            if (vertical != 0)
            {
                moves.Add($"{MeasurementText.Mm(Math.Abs(vertical))} para {(vertical > 0 ? "baixo" : "cima")}");
            }

            return moves.Count == 0
                ? "A impressão já está na posição certa. Nenhuma correção é necessária."
                : $"A impressão será movida {string.Join(" e ", moves)}.";
        }
    }

    public bool IsOverLimit =>
        Math.Abs(Result.XMm) > PrinterConfiguration.MaxOffsetMm || Math.Abs(Result.YMm) > PrinterConfiguration.MaxOffsetMm;

    private bool HasCorrection => Correction != default;

    /// <summary>Deslocamento em relação ao que está em uso.</summary>
    private (double Horizontal, double Vertical) Correction =>
        (Math.Round(Result.XMm - _current.XMm, 2), Math.Round(Result.YMm - _current.YMm, 2));

    private CalibrationOffset Result => CalibrationCalculator.Calculate(
        _current,
        MeasuredLeft ?? CalibrationCalculator.FrameDistanceMm,
        MeasuredTop ?? CalibrationCalculator.FrameDistanceMm);

    [RelayCommand]
    private Task PrintTestAsync() => _printTest(new SizeMm(LabelWidth ?? 50, LabelHeight ?? 30));

    [RelayCommand(CanExecute = nameof(CanApply))]
    private void Apply() => Close(Result);

    private bool CanApply() => !IsOverLimit && HasCorrection;
}
