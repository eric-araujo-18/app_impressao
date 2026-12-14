using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Printing;

namespace LabelStudio.Desktop.ViewModels.Dialogs;

/// <summary>Impressora encontrada no Windows, como aparece na lista.</summary>
/// <param name="Printer">Fila encontrada.</param>
/// <param name="IsAdded">Já existe uma configuração para ela.</param>
public sealed record QueueOption(DiscoveredPrinter Printer, bool IsAdded)
{
    public string Details => $"{Printer.DriverName} · {Printer.PortName}";

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"{Printer.QueueName}. {Details}";
}

/// <summary>Inclusão de uma impressora: instalada no Windows, na rede, na porta serial ou simulada.</summary>
public sealed partial class AddPrinterDialogViewModel : DialogViewModel<PrinterConfiguration>
{
    private readonly IPrinterConfigurationService _configurations;
    private readonly IPrinterModelCatalog _catalog;
    private readonly IPrinterDiscovery _discovery;
    private readonly IReadOnlyList<PrinterConfiguration> _existing;
    private string _suggestedName = string.Empty;

    public AddPrinterDialogViewModel(
        IPrinterConfigurationService configurations,
        IPrinterModelCatalog catalog,
        IPrinterDiscovery discovery,
        IReadOnlyList<PrinterConfiguration> existing)
    {
        _configurations = configurations;
        _catalog = catalog;
        _discovery = discovery;
        _existing = existing;
        Model = catalog.Get(PrinterConfigurationService.ReferenceProfileId).Profile;
        _ = RefreshQueuesAsync();
    }

    public override string Title => "Adicionar impressora";

    public override double Width => 640;

    public override ICommand AcceptCommand => AddCommand;

    public ObservableCollection<QueueOption> Queues { get; } = [];

    public ObservableCollection<string> SerialPorts { get; } = [];

    public static IReadOnlyList<int> BaudRates => PrinterEditorViewModel.BaudRates;

    /// <summary>Modelos possíveis para a conexão escolhida: fora do Windows é preciso uma linguagem nativa.</summary>
    public IReadOnlyList<PrinterProfile> Models =>
        [.. _catalog.Models.Select(model => model.Profile).Where(profile => IsWindowsQueue || FindNativeLanguage(profile) is not null)];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Models), nameof(IsWindowsQueue), nameof(IsTcp), nameof(IsSerial), nameof(IsSimulation))]
    public partial PrinterConnectionKind ConnectionKind { get; set; }

    public bool IsWindowsQueue => ConnectionKind == PrinterConnectionKind.WindowsQueue;

    public bool IsTcp => ConnectionKind == PrinterConnectionKind.Tcp;

    public bool IsSerial => ConnectionKind == PrinterConnectionKind.Serial;

    public bool IsSimulation => ConnectionKind == PrinterConnectionKind.Simulation;

    [ObservableProperty]
    public partial QueueOption? SelectedQueue { get; set; }

    [ObservableProperty]
    public partial bool IsSearching { get; private set; }

    /// <summary>Verdadeiro quando a busca terminou e o Windows não tem nenhuma impressora.</summary>
    [ObservableProperty]
    public partial bool HasNoQueues { get; private set; }

    [ObservableProperty]
    public partial string SearchProblem { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModelDescription))]
    public partial PrinterProfile? Model { get; set; }

    public string ModelDescription => Model?.Description ?? string.Empty;

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    public static int NameMaxLength => PrinterConfiguration.NameMaxLength;

    [ObservableProperty]
    public partial string Host { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double? TcpPort { get; set; } = 9100;

    [ObservableProperty]
    public partial string? SerialPort { get; set; }

    [ObservableProperty]
    public partial int BaudRate { get; set; } = 9600;

    [ObservableProperty]
    public partial string Error { get; private set; } = string.Empty;

    partial void OnConnectionKindChanged(PrinterConnectionKind value)
    {
        Error = string.Empty;
        if (IsSerial)
        {
            RefreshPorts();
        }

        // Ao trocar a conexão, a lista de modelos muda e o escolhido pode deixar de existir nela.
        var models = Models;
        if (Model is null || !models.Contains(Model))
        {
            Model = models[0];
        }

        SuggestName();
    }

    partial void OnSelectedQueueChanged(QueueOption? value)
    {
        if (value is not null)
        {
            Model = _catalog.Get(value.Printer.SuggestedProfileId).Profile;
            SuggestName();
        }
    }

    partial void OnModelChanged(PrinterProfile? value) => SuggestName();

    [RelayCommand]
    private async Task RefreshQueuesAsync()
    {
        IsSearching = true;
        HasNoQueues = false;
        SearchProblem = string.Empty;
        try
        {
            var found = await _discovery.FindQueuesAsync();
            Queues.Clear();
            foreach (var queue in found
                .OrderByDescending(queue => queue.IsKnownModel)
                .ThenBy(queue => queue.QueueName, StringComparer.CurrentCultureIgnoreCase))
            {
                Queues.Add(new QueueOption(queue, _existing.Any(printer =>
                    printer.ConnectionKind == PrinterConnectionKind.WindowsQueue && printer.QueueName == queue.QueueName)));
            }

            HasNoQueues = Queues.Count == 0;
            SelectedQueue = Queues.FirstOrDefault(option => option.Printer.IsKnownModel && !option.IsAdded);
        }
        catch (PrinterCommunicationException exception)
        {
            SearchProblem = exception.Message;
        }
        finally
        {
            IsSearching = false;
        }
    }

    [RelayCommand]
    private void RefreshPorts()
    {
        SerialPorts.Clear();
        foreach (var port in _discovery.GetSerialPorts())
        {
            SerialPorts.Add(port);
        }

        SerialPort = SerialPorts.FirstOrDefault();
    }

    [RelayCommand]
    private async Task AddAsync()
    {
        if (Model is not { } model)
        {
            return;
        }

        if (IsWindowsQueue && SelectedQueue is null)
        {
            Error = "Escolha uma impressora da lista.";
            return;
        }

        var result = await _configurations.SaveAsync(CreateConfiguration(model));
        Error = result.ErrorMessage;
        if (result.Succeeded)
        {
            Close(result.Value);
        }
    }

    private static LanguageSupport? FindNativeLanguage(PrinterProfile profile) =>
        profile.Languages.FirstOrDefault(support => support.Language != PrinterLanguage.WindowsDriver);

    private PrinterConfiguration CreateConfiguration(PrinterProfile model)
    {
        if (IsWindowsQueue)
        {
            var queue = SelectedQueue!.Printer with { SuggestedProfileId = model.Id };
            var printer = _configurations.CreateFromQueue(queue);
            printer.Name = Name;
            return printer;
        }

        return new PrinterConfiguration
        {
            Name = Name,
            ProfileId = model.Id,
            ConnectionKind = ConnectionKind,
            Host = Host,
            TcpPort = (int)(TcpPort ?? 9100),
            SerialPortName = SerialPort ?? string.Empty,
            SerialBaudRate = BaudRate,
            Language = FindNativeLanguage(model)!.Language,
            Dpi = model.Resolutions.Count > 0 ? model.Resolutions[0].Resolution.Dpi : 203,
        };
    }

    /// <summary>Sugere um nome livre enquanto o usuário não digitar o próprio.</summary>
    private void SuggestName()
    {
        if (Name.Length > 0 && Name != _suggestedName)
        {
            return;
        }

        var model = Model?.DisplayName ?? "Impressora";
        _suggestedName = FindFreeName(ConnectionKind switch
        {
            PrinterConnectionKind.WindowsQueue => SelectedQueue?.Printer.QueueName ?? string.Empty,
            PrinterConnectionKind.Tcp => $"{model} (rede)",
            PrinterConnectionKind.Serial => $"{model} (serial)",
            _ => $"Simulador ({model})",
        });
        Name = _suggestedName;
    }

    private string FindFreeName(string name)
    {
        var candidate = name;
        for (var number = 2; name.Length > 0 && IsUsed(candidate); number++)
        {
            candidate = $"{name} {number}";
        }

        return candidate;
    }

    private bool IsUsed(string name) => _existing.Any(printer => string.Equals(printer.Name, name, StringComparison.OrdinalIgnoreCase));
}
