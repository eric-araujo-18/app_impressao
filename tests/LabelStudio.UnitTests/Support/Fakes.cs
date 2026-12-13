using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;

namespace LabelStudio.UnitTests.Support;

/// <summary>Conexão que guarda o que foi enviado e responde o que o teste definir.</summary>
internal sealed class FakeTransport(PrinterConnectionKind kind, bool canReceive = false) : IPrintTransport
{
    public List<byte[]> Sent { get; } = [];

    public List<byte[]> Queries { get; } = [];

    public byte[] Reply { get; set; } = [];

    public Exception? Failure { get; set; }

    public Exception? QueryFailure { get; set; }

    public PrinterConnectionKind Kind => kind;

    public bool CanReceive => canReceive;

    public Task<PrintResult> SendAsync(PrinterConfiguration printer, string jobName, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        if (Failure is not null)
        {
            throw Failure;
        }

        Sent.Add(data.ToArray());
        return Task.FromResult(new PrintResult(PrintOutcome.SentToDevice, "Dados enviados."));
    }

    public Task<byte[]> QueryAsync(PrinterConfiguration printer, ReadOnlyMemory<byte> command, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        Queries.Add(command.ToArray());
        return QueryFailure is null ? Task.FromResult(Reply) : throw QueryFailure;
    }
}

internal sealed class FakeWindowsDriver : IWindowsDriverPrinter
{
    public WindowsDriverInfo? Info { get; set; } = new(203, 108);

    public List<PrintPlan> Printed { get; } = [];

    public WindowsDriverInfo? GetInfo(string queueName) => Info;

    public Task<PrintResult> PrintAsync(PrintPlan plan, CancellationToken cancellationToken = default)
    {
        Printed.Add(plan);
        return Task.FromResult(new PrintResult(PrintOutcome.SpoolerCompleted, "Enviado pelo driver.", "7"));
    }
}

internal sealed class FakeSimulator : IPrintSimulator
{
    public List<(PrintPlan Plan, NativePrintJob? Job)> Simulated { get; } = [];

    public Task<PrintResult> SimulateAsync(PrintPlan plan, NativePrintJob? nativeJob, CancellationToken cancellationToken = default)
    {
        Simulated.Add((plan, nativeJob));
        return Task.FromResult(new PrintResult(PrintOutcome.Simulated, "Simulação."));
    }
}

internal sealed class FakeDiscovery : IPrinterDiscovery
{
    public List<DiscoveredPrinter> Queues { get; } = [];

    public Exception? Failure { get; set; }

    public PrinterStatusReport QueueStatus { get; set; } = new(true, false, "Fila do Windows: sem avisos.");

    public Task<IReadOnlyList<DiscoveredPrinter>> FindQueuesAsync(CancellationToken cancellationToken = default) =>
        Failure is null ? Task.FromResult<IReadOnlyList<DiscoveredPrinter>>(Queues) : throw Failure;

    public IReadOnlyList<string> GetSerialPorts() => [];

    public Task<PrinterStatusReport> GetQueueStatusAsync(string queueName, CancellationToken cancellationToken = default) =>
        Task.FromResult(QueueStatus);
}

internal sealed class FakeHistory : IPrintHistoryService
{
    public event EventHandler? Changed;

    public List<(PrintPlan Plan, PrintResult Result)> Recorded { get; } = [];

    public Exception? Failure { get; set; }

    public Task<IReadOnlyList<PrintHistoryEntry>> SearchAsync(string? text, int limit, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PrintHistoryEntry>>([]);

    public Task RecordAsync(PrintPlan plan, PrintResult result, CancellationToken cancellationToken = default)
    {
        if (Failure is not null)
        {
            throw Failure;
        }

        Recorded.Add((plan, result));
        Changed?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task ClearAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
}

/// <summary>Repositórios em memória para testar os serviços sem banco.</summary>
internal sealed class InMemoryPrinters : IPrinterConfigurationRepository
{
    private readonly List<PrinterConfiguration> _items = [];

    public Task<IReadOnlyList<PrinterConfiguration>> GetAllAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<PrinterConfiguration>>([.. _items.Select(item => item.Clone())]);

    public Task<PrinterConfiguration?> FindAsync(int id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_items.Find(item => item.Id == id)?.Clone());

    public Task SaveAsync(PrinterConfiguration printer, CancellationToken cancellationToken = default)
    {
        if (printer.Id == 0)
        {
            printer.Id = _items.Count == 0 ? 1 : _items.Max(item => item.Id) + 1;
        }

        _items.RemoveAll(item => item.Id == printer.Id);
        _items.Add(printer.Clone());
        _items.Sort((first, second) => first.Id.CompareTo(second.Id));
        return Task.CompletedTask;
    }

    public Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        _items.RemoveAll(item => item.Id == id);
        return Task.CompletedTask;
    }

    public Task SetDefaultAsync(int id, CancellationToken cancellationToken = default)
    {
        _items.ForEach(item => item.IsDefault = item.Id == id);
        return Task.CompletedTask;
    }
}
