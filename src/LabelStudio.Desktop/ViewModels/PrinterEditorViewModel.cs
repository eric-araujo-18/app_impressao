using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Services;
using LabelStudio.Desktop.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Printing;

namespace LabelStudio.Desktop.ViewModels;

/// <summary>
/// Configuração de uma impressora. As alterações válidas são gravadas sozinhas pouco depois de feitas; as inválidas mostram o
/// motivo e não são gravadas.
/// </summary>
public sealed partial class PrinterEditorViewModel : ObservableObject
{
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);

    private readonly IPrinterConfigurationService _configurations;
    private readonly ErrorReporter _errors;
    private readonly DispatcherTimer _timer;

    public PrinterEditorViewModel(
        PrinterConfiguration printer,
        IPrinterConfigurationService configurations,
        IPrinterModelCatalog catalog,
        IPrinterDiscovery discovery,
        ErrorReporter errors)
    {
        Printer = printer.Clone();
        _configurations = configurations;
        _errors = errors;
        Profile = catalog.Get(printer.ProfileId).Profile;
        Languages = [.. Profile.Languages.Select(support => new Choice<PrinterLanguage>(support.Language, support.Language.ToDisplayName()))];
        Resolutions = [.. Profile.Resolutions.Select(capability => new Choice<int>(
            capability.Resolution.Dpi,
            capability.Note is null ? $"{capability.Resolution}" : $"{capability.Resolution} ({capability.Note})"))];
        Speeds = [new(null, "Ajustada na impressora"), .. Profile.SpeedsIps.Select(speed => new Choice<int?>(speed, $"{speed} pol./s"))];
        SerialPorts = printer.ConnectionKind == PrinterConnectionKind.Serial
            ? [.. discovery.GetSerialPorts().Append(printer.SerialPortName).Where(port => port.Length > 0).Distinct()]
            : [];
        _timer = new DispatcherTimer { Interval = SaveDelay };
        _timer.Tick += async (_, _) =>
        {
            _timer.Stop();
            await SaveAsync();
        };
    }

    /// <summary>Cópia em edição.</summary>
    public PrinterConfiguration Printer { get; }

    public PrinterProfile Profile { get; }

    public IReadOnlyList<Choice<PrinterLanguage>> Languages { get; }

    public IReadOnlyList<Choice<int>> Resolutions { get; }

    public IReadOnlyList<Choice<int?>> Speeds { get; }

    public IReadOnlyList<string> SerialPorts { get; }

    public static IReadOnlyList<int> BaudRates { get; } = [4800, 9600, 19200, 38400, 57600, 115200];

    public static IReadOnlyList<Choice<MediaSensing>> Sensings { get; } =
    [
        new(MediaSensing.PrinterDefault, "O que está na impressora"),
        new(MediaSensing.Gap, "Espaço entre etiquetas (gap)"),
        new(MediaSensing.BlackMark, "Tarja preta no verso"),
        new(MediaSensing.Continuous, "Papel contínuo"),
    ];

    public static IReadOnlyList<Choice<PrintMethod>> Methods { get; } =
    [
        new(PrintMethod.PrinterDefault, "O que está na impressora"),
        new(PrintMethod.DirectThermal, "Térmica direta (sem ribbon)"),
        new(PrintMethod.ThermalTransfer, "Transferência térmica (com ribbon)"),
    ];

    public IReadOnlyList<Choice<PostPrintAction>> PostPrintActions =>
    [
        new(PostPrintAction.PrinterDefault, "O que está na impressora"),
        new(PostPrintAction.TearOff, "Avançar para destacar"),
        .. Profile.PeelOffHeightMm is null ? [] : new[] { new Choice<PostPrintAction>(PostPrintAction.PeelOff, "Descolar (acessório Peel Off)") },
    ];

    public static IReadOnlyList<Choice<NativeOutputStyle>> OutputStyles { get; } =
    [
        new(NativeOutputStyle.NativeCommands, "Códigos nativos e textos em alta resolução (recomendado)"),
        new(NativeOutputStyle.FullGraphic, "Etiqueta inteira como imagem"),
    ];

    /// <summary>Mensagem do primeiro problema que impede a gravação.</summary>
    [ObservableProperty]
    public partial string Error { get; private set; } = string.Empty;

    /// <summary>Confirmação discreta de que tudo está gravado.</summary>
    [ObservableProperty]
    public partial bool IsSaved { get; private set; }

    public bool IsSimulation => Printer.IsSimulation;

    public bool IsWindowsQueue => Printer.ConnectionKind == PrinterConnectionKind.WindowsQueue;

    public bool IsTcp => Printer.ConnectionKind == PrinterConnectionKind.Tcp;

    public bool IsSerial => Printer.ConnectionKind == PrinterConnectionKind.Serial;

    /// <summary>Com o driver do Windows, resolução e ajustes mecânicos são os do próprio driver.</summary>
    public bool UsesNativeLanguage => Printer.Language != PrinterLanguage.WindowsDriver;

    public bool HasResolutionChoice => Resolutions.Count > 0;

    public bool CanQueryAfterPrint => IsTcp || IsSerial;

    public bool ShowsDarkness => UsesNativeLanguage && Profile.Darkness is not null;

    public double DarknessMinimum => Profile.Darkness?.Minimum ?? 0;

    public double DarknessMaximum => Profile.Darkness?.Maximum ?? 30;

    public string Connection => Printer.DescribeConnection();

    /// <summary>Origem da informação de que a linguagem funciona neste modelo.</summary>
    public string LanguageNotes => Profile.FindLanguage(Printer.Language)?.Notes ?? string.Empty;

    public bool NeedsConfirmation => Profile.FindLanguage(Printer.Language)?.Evidence == EvidenceLevel.LanguageReference;

    public string LimitsText
    {
        get
        {
            var width = Profile.FindResolution(Printer.Dpi)?.PrintableWidthMm;
            List<string> parts = [];
            if (width is { } printable)
            {
                parts.Add($"largura útil de {Domain.Services.MeasurementText.Mm(printable)}");
            }

            if (Profile.MediaWidthMm is { Minimum: { } minimum, Maximum: { } maximum })
            {
                parts.Add($"papel de {minimum:0.##} a {Domain.Services.MeasurementText.Mm(maximum)}");
            }

            if (Profile.LabelHeightMm is { Minimum: { } shortest, Maximum: { } longest })
            {
                parts.Add($"altura de {shortest:0.##} a {Domain.Services.MeasurementText.Mm(longest)}");
            }

            return parts.Count == 0 ? string.Empty : $"Limites do modelo: {string.Join(", ", parts)}.";
        }
    }

    public string Name
    {
        get => Printer.Name;
        set => Change(() => Printer.Name = value);
    }

    public PrinterLanguage Language
    {
        get => Printer.Language;
        set => Change(() => Printer.Language = value);
    }

    public int Dpi
    {
        get => Printer.Dpi;
        set => Change(() => Printer.Dpi = value);
    }

    public NativeOutputStyle OutputStyle
    {
        get => Printer.OutputStyle;
        set => Change(() => Printer.OutputStyle = value);
    }

    public double? PrintableWidthOverride
    {
        get => Printer.PrintableWidthOverrideMm;
        set => Change(() => Printer.PrintableWidthOverrideMm = value);
    }

    public int? Speed
    {
        get => Printer.SpeedIps;
        set => Change(() => Printer.SpeedIps = value);
    }

    public double? Darkness
    {
        get => Printer.Darkness;
        set => Change(() => Printer.Darkness = value is null ? null : (int)value);
    }

    public MediaSensing Sensing
    {
        get => Printer.Sensing;
        set => Change(() => Printer.Sensing = value);
    }

    public double? MediaGap
    {
        get => Printer.MediaGapMm;
        set => Change(() => Printer.MediaGapMm = value ?? PrinterConfiguration.DefaultMediaGapMm);
    }

    public PrintMethod Method
    {
        get => Printer.Method;
        set => Change(() => Printer.Method = value);
    }

    public PostPrintAction PostPrint
    {
        get => Printer.PostPrint;
        set => Change(() => Printer.PostPrint = value);
    }

    public double? TearOffAdjust
    {
        get => Printer.TearOffAdjustMm;
        set => Change(() => Printer.TearOffAdjustMm = value);
    }

    public double TearOffLimit => Profile.MaxTearOffAdjustMm ?? 0;

    public double TearOffMinimum => -TearOffLimit;

    public bool ShowsTearOff => UsesNativeLanguage && Profile.MaxTearOffAdjustMm is not null;

    public static double OffsetMaximum => PrinterConfiguration.MaxOffsetMm;

    public static double OffsetMinimum => -PrinterConfiguration.MaxOffsetMm;

    public double? OffsetX
    {
        get => Printer.OffsetXMm;
        set => Change(() => Printer.OffsetXMm = value ?? 0);
    }

    public double? OffsetY
    {
        get => Printer.OffsetYMm;
        set => Change(() => Printer.OffsetYMm = value ?? 0);
    }

    public string Host
    {
        get => Printer.Host;
        set => Change(() => Printer.Host = value);
    }

    public double? TcpPort
    {
        get => Printer.TcpPort;
        set => Change(() => Printer.TcpPort = (int)(value ?? 9100));
    }

    public string SerialPortName
    {
        get => Printer.SerialPortName;
        set => Change(() => Printer.SerialPortName = value ?? string.Empty);
    }

    public int SerialBaudRate
    {
        get => Printer.SerialBaudRate;
        set => Change(() => Printer.SerialBaudRate = value);
    }

    public bool QueryStatusAfterPrint
    {
        get => Printer.QueryStatusAfterPrint;
        set => Change(() => Printer.QueryStatusAfterPrint = value);
    }

    /// <summary>Grava imediatamente o que estiver pendente.</summary>
    /// <returns>Falso quando a configuração tem um problema.</returns>
    public async Task<bool> FlushAsync()
    {
        if (_timer.IsEnabled)
        {
            _timer.Stop();
            await SaveAsync();
        }

        return Error.Length == 0;
    }

    private void Change(Action change)
    {
        change();
        IsSaved = false;
        OnPropertyChanged(string.Empty);
        _timer.Stop();
        _timer.Start();
    }

    private async Task SaveAsync()
    {
        try
        {
            // O serviço recebe uma cópia, para que continuar digitando não altere o que está sendo gravado.
            var result = await _configurations.SaveAsync(Printer.Clone());
            Error = result.ErrorMessage;
            IsSaved = result.Succeeded;
        }
        catch (Exception exception)
        {
            _errors.Report(exception, "Falha ao gravar a configuração da impressora.");
        }
    }
}
