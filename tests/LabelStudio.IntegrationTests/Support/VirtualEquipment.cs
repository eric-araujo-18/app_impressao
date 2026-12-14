using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Desktop.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LabelStudio.IntegrationTests.Support;

/// <summary>
/// Impressoras e janelas de arquivo de mentira para os testes de interface. As filas reais do computador ficam fora de
/// alcance: tudo o que seria transmitido é guardado em <see cref="Sent"/>.
/// </summary>
internal sealed class VirtualEquipment : IPrinterDiscovery, IWindowsDriverPrinter, IFilePicker
{
    public List<DiscoveredPrinter> Queues { get; } = [];

    /// <summary>O que teria sido transmitido a uma impressora.</summary>
    public List<byte[]> Sent { get; } = [];

    /// <summary>Motivo de falha para o próximo envio; vazio quando a impressora está acessível.</summary>
    public string Failure { get; set; } = string.Empty;

    /// <summary>Resposta da próxima janela de abrir ou salvar; nulo equivale a cancelar.</summary>
    public string? NextPath { get; set; }

    public static DiscoveredPrinter ElginQueue { get; } =
        new("ELGIN L42PRO FULL", "ELGIN L42PRO FULL", "USB001", IsSystemDefault: false, IsOffline: false, "elgin-l42-pro-full", IsKnownModel: true);

    public void Install(IServiceCollection services)
    {
        services.RemoveAll<IPrintTransport>();
        foreach (var kind in new[] { PrinterConnectionKind.WindowsQueue, PrinterConnectionKind.Tcp, PrinterConnectionKind.Serial })
        {
            services.AddSingleton<IPrintTransport>(new Transport(this, kind));
        }

        services.AddSingleton<IPrinterDiscovery>(this);
        services.AddSingleton<IWindowsDriverPrinter>(this);
        services.AddSingleton<IFilePicker>(this);
    }

    public Task<IReadOnlyList<DiscoveredPrinter>> FindQueuesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<DiscoveredPrinter>>([.. Queues]);

    public IReadOnlyList<string> GetSerialPorts() => ["COM3"];

    public Task<PrinterStatusReport> GetQueueStatusAsync(string queueName, CancellationToken cancellationToken = default) =>
        Task.FromResult(new PrinterStatusReport(IsRecognized: true, HasProblem: false, "A fila do Windows está pronta."));

    public WindowsDriverInfo? GetInfo(string queueName) => null;

    public Task<PrintResult> PrintAsync(PrintPlan plan, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("Os testes de interface não usam o driver do Windows.");

    public string? PickFileToOpen(string title, params FileFilter[] filters) => NextPath;

    public string? PickFileToSave(string title, string suggestedName, FileFilter filter, string? directory = null) =>
        NextPath is null ? null : Path.ChangeExtension(NextPath, filter.Extension);

    public string? PickFolder(string title, string? initialDirectory = null) => NextPath;

    private sealed class Transport(VirtualEquipment equipment, PrinterConnectionKind kind) : IPrintTransport
    {
        public PrinterConnectionKind Kind => kind;

        public bool CanReceive => false;

        public Task<PrintResult> SendAsync(
            PrinterConfiguration printer,
            string jobName,
            ReadOnlyMemory<byte> data,
            CancellationToken cancellationToken = default)
        {
            if (equipment.Failure.Length > 0)
            {
                throw new PrinterCommunicationException(equipment.Failure);
            }

            equipment.Sent.Add(data.ToArray());
            return Task.FromResult(new PrintResult(PrintOutcome.Queued, "A etiqueta está na fila do Windows."));
        }

        public Task<byte[]> QueryAsync(
            PrinterConfiguration printer,
            ReadOnlyMemory<byte> command,
            TimeSpan timeout,
            CancellationToken cancellationToken = default) => Task.FromResult(Array.Empty<byte>());
    }
}
