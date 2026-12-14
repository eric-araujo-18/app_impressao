using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Printing;

/// <summary>
/// Ajustes efetivos de um envio, já combinando impressora, modelo de etiqueta e escolhas do momento.
/// Valores nulos ou "PrinterDefault" significam que nenhum comando é enviado e vale o que está gravado na impressora.
/// </summary>
public sealed record PrintJobSettings
{
    public int Copies { get; init; } = 1;

    public int? SpeedIps { get; init; }

    public int? Darkness { get; init; }

    public MediaSensing Sensing { get; init; }

    public PrintMethod Method { get; init; }

    public PostPrintAction PostPrint { get; init; }

    public double? TearOffAdjustMm { get; init; }

    /// <summary>Distância entre formulários consecutivos no rolo, em milímetros.</summary>
    public double GapMm { get; init; }

    public NativeOutputStyle OutputStyle { get; init; }

    public static PrintJobSettings Create(PrinterConfiguration printer, LabelDocument document, PrintOptions options)
    {
        ArgumentNullException.ThrowIfNull(printer);
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(options);
        return new PrintJobSettings
        {
            Copies = options.Copies,
            SpeedIps = options.SpeedIps ?? printer.SpeedIps,
            Darkness = options.Darkness ?? printer.Darkness,
            Sensing = printer.Sensing,
            Method = printer.Method,
            PostPrint = printer.PostPrint,
            TearOffAdjustMm = printer.TearOffAdjustMm,
            GapMm = document.Composition.UsesOneFormPerLabel ? document.Composition.SpacingMm : printer.MediaGapMm,
            OutputStyle = printer.OutputStyle,
        };
    }

    /// <summary>Descrição legível para a confirmação e o histórico.</summary>
    public string Describe()
    {
        List<string> parts =
        [
            SpeedIps is { } speed ? $"Velocidade: {speed} pol./s" : "Velocidade: ajustada na impressora",
            Darkness is { } darkness ? $"Densidade: {darkness}" : "Densidade: ajustada na impressora",
            Sensing switch
            {
                MediaSensing.Gap => "Sensor: gap",
                MediaSensing.BlackMark => "Sensor: tarja preta",
                MediaSensing.Continuous => "Papel contínuo",
                _ => "Sensor: ajustado na impressora",
            },
        ];
        switch (Method)
        {
            case PrintMethod.DirectThermal:
                parts.Add("Térmica direta");
                break;
            case PrintMethod.ThermalTransfer:
                parts.Add("Transferência térmica");
                break;
        }

        if (TearOffAdjustMm is { } adjust && adjust != 0)
        {
            parts.Add($"Ajuste de destaque: {MeasurementText.Mm(adjust)}");
        }

        return string.Join("; ", parts);
    }
}
