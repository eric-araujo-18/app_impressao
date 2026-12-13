using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Printing;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Validators;

/// <summary>Regras do cadastro de impressoras: nome, conexão e ajustes compatíveis com o modelo.</summary>
public static class PrinterConfigurationValidator
{
    public const double MinPrintableWidthMm = 10;
    public const double MaxPrintableWidthMm = 300;

    public static IReadOnlyList<ValidationIssue> Validate(PrinterConfiguration printer, PrinterProfile profile)
    {
        ArgumentNullException.ThrowIfNull(printer);
        ArgumentNullException.ThrowIfNull(profile);
        var issues = new List<ValidationIssue>();
        if (string.IsNullOrWhiteSpace(printer.Name))
        {
            issues.Add(ValidationIssue.Error("printer.name.required", "Dê um nome para a impressora."));
        }
        else if (printer.Name.Length > PrinterConfiguration.NameMaxLength)
        {
            issues.Add(ValidationIssue.Error(
                "printer.name.length",
                $"O nome pode ter no máximo {PrinterConfiguration.NameMaxLength} caracteres."));
        }

        ValidateConnection(printer, issues);
        ValidateMeasures(printer, profile, issues);
        issues.AddRange(PrintCompatibilityValidator.ValidateConfiguration(profile, printer));
        return issues;
    }

    private static void ValidateConnection(PrinterConfiguration printer, List<ValidationIssue> issues)
    {
        switch (printer.ConnectionKind)
        {
            case PrinterConnectionKind.WindowsQueue when string.IsNullOrWhiteSpace(printer.QueueName):
                issues.Add(ValidationIssue.Error("printer.queue.required", "Escolha uma impressora instalada no Windows."));
                break;
            case PrinterConnectionKind.Tcp when string.IsNullOrWhiteSpace(printer.Host):
                issues.Add(ValidationIssue.Error("printer.host.required", "Informe o endereço IP da impressora."));
                break;
            case PrinterConnectionKind.Tcp when Uri.CheckHostName(printer.Host.Trim()) == UriHostNameType.Unknown:
                issues.Add(ValidationIssue.Error("printer.host.invalid", "O endereço da impressora não é válido. Exemplo: 192.168.0.50."));
                break;
            case PrinterConnectionKind.Tcp when printer.TcpPort is < 1 or > 65535:
                issues.Add(ValidationIssue.Error("printer.port.invalid", "A porta deve ficar entre 1 e 65535. O padrão é 9100."));
                break;
            case PrinterConnectionKind.Serial when string.IsNullOrWhiteSpace(printer.SerialPortName):
                issues.Add(ValidationIssue.Error("printer.serial.required", "Escolha a porta serial da impressora."));
                break;
        }

        if (printer.Language == PrinterLanguage.WindowsDriver
            && printer.ConnectionKind is PrinterConnectionKind.Tcp or PrinterConnectionKind.Serial)
        {
            issues.Add(ValidationIssue.Error(
                "printer.driver.connection",
                "O driver do Windows só funciona com uma impressora instalada no Windows."));
        }
    }

    private static void ValidateMeasures(PrinterConfiguration printer, PrinterProfile profile, List<ValidationIssue> issues)
    {
        if (!(printer.MediaGapMm >= 0 && printer.MediaGapMm <= PrinterConfiguration.MaxMediaGapMm))
        {
            issues.Add(ValidationIssue.Error(
                "printer.gap",
                $"O espaço entre etiquetas do rolo deve ficar entre 0 e {MeasurementText.Mm(PrinterConfiguration.MaxMediaGapMm)}."));
        }

        if (profile.AllowsPrintableWidthOverride
            && printer.PrintableWidthOverrideMm is { } width
            && !(width >= MinPrintableWidthMm && width <= MaxPrintableWidthMm))
        {
            issues.Add(ValidationIssue.Error(
                "printer.width",
                $"A largura útil deve ficar entre {MeasurementText.Mm(MinPrintableWidthMm)} e {MeasurementText.Mm(MaxPrintableWidthMm)}."));
        }

        if (printer.TearOffAdjustMm is { } adjust
            && profile.MaxTearOffAdjustMm is { } limit
            && Math.Abs(adjust) > limit + RectMm.Tolerance)
        {
            issues.Add(ValidationIssue.Error(
                "printer.tearoff",
                $"O ajuste de destaque aceita até {MeasurementText.Mm(limit)} para frente ou para trás."));
        }
    }
}
