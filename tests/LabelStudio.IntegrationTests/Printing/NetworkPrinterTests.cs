using System.Net;
using System.Net.Sockets;
using System.Text;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Application.Services;
using LabelStudio.Application.UseCases;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Printers.Elgin;
using LabelStudio.IntegrationTests.Support;

namespace LabelStudio.IntegrationTests.Printing;

/// <summary>Impressão por rede contra um servidor local que faz o papel da impressora.</summary>
public sealed class NetworkPrinterTests : IAsyncLifetime
{
    private readonly AppFixture _app = new();

    private static CancellationToken Token => AppFixture.Token;

    public async ValueTask InitializeAsync() => await _app.Get<StartupUseCase>().ExecuteAsync(Token);

    public ValueTask DisposeAsync()
    {
        _app.Dispose();
        return ValueTask.CompletedTask;
    }

    private static PrinterConfiguration CreatePrinter(int port, bool queryStatus = false) => new()
    {
        Name = "Elgin em rede",
        ProfileId = ElginL42ProFull.ProfileId,
        ConnectionKind = PrinterConnectionKind.Tcp,
        Host = "127.0.0.1",
        TcpPort = port,
        QueryStatusAfterPrint = queryStatus,
    };

    private async Task<LabelDocument> CreateDocumentAsync()
    {
        var template = (await _app.Get<ITemplateService>().GetAllAsync(Token)).Single(item => item.Name == "Etiqueta de preço");
        return template.ToDocument([new LabelContent { ProductName = "Café torrado", Price = 18.9m, Barcode = "5901234123457" }]);
    }

    [Fact]
    public async Task Impressora_recebe_exatamente_os_comandos_planejados_e_o_envio_fica_no_historico()
    {
        using var printer = new LoopbackPrinter(reply: null);
        var service = _app.Get<IPrinterService>();
        var plan = service.CreatePlan(await CreateDocumentAsync(), CreatePrinter(printer.Port), new PrintOptions { Copies = 2 });
        Assert.True(plan.CanPrint, string.Join(" ", plan.Issues.Select(issue => issue.Message)));

        var result = await service.PrintAsync(plan, Token);
        Assert.Equal(PrintOutcome.SentToDevice, result.Outcome);
        Assert.Equal(service.GenerateCommands(plan)!.Data, await printer.WaitForDataAsync(Token));

        var entry = Assert.Single(await _app.Get<IPrintHistoryService>().SearchAsync("cafe", 10, Token));
        Assert.Equal(PrintOutcome.SentToDevice, entry.Outcome);
        Assert.Equal("Etiqueta de preço", entry.TemplateName);
        Assert.Equal((2, 4), (entry.Copies, entry.TotalLabels));
        Assert.Contains("127.0.0.1", entry.Connection, StringComparison.Ordinal);
        Assert.NotNull(LabelDocumentSerializer.TryDeserialize(entry.DocumentJson));
    }

    [Theory]
    [InlineData("NNNNNNNN", PrintOutcome.DeviceConfirmed)]
    [InlineData("NYNNNNNN", PrintOutcome.SentToDevice)]
    public async Task Resposta_da_impressora_define_se_ha_confirmacao(string reply, PrintOutcome expected)
    {
        using var printer = new LoopbackPrinter(reply);
        var service = _app.Get<IPrinterService>();
        var plan = service.CreatePlan(await CreateDocumentAsync(), CreatePrinter(printer.Port, queryStatus: true), PrintOptions.Default);
        var result = await service.PrintAsync(plan, Token);
        Assert.Equal(expected, result.Outcome);
    }

    [Fact]
    public async Task Impressora_desligada_gera_falha_clara_e_registrada()
    {
        int freePort;
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            freePort = ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        var service = _app.Get<IPrinterService>();
        var plan = service.CreatePlan(await CreateDocumentAsync(), CreatePrinter(freePort), PrintOptions.Default);
        var result = await service.PrintAsync(plan, Token);
        Assert.Equal(PrintOutcome.Failed, result.Outcome);
        Assert.Contains("127.0.0.1", result.Message, StringComparison.Ordinal);
        Assert.Equal(PrintOutcome.Failed, Assert.Single(await _app.Get<IPrintHistoryService>().SearchAsync(null, 10, Token)).Outcome);
    }

    [Fact]
    public async Task Consulta_de_status_interpreta_a_resposta()
    {
        using var printer = new LoopbackPrinter("NNYNNNNN");
        var result = await _app.Get<IPrinterService>().RunUtilityAsync(CreatePrinter(printer.Port), PrinterUtility.QueryStatus, Token);
        Assert.True(result.Status!.HasProblem);
        Assert.Contains("sem ribbon", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Impressora_que_nao_responde_a_consulta_nao_trava_o_aplicativo()
    {
        using var printer = new LoopbackPrinter(reply: null);
        var result = await _app.Get<IPrinterService>().RunUtilityAsync(CreatePrinter(printer.Port), PrinterUtility.QueryStatus, Token);
        Assert.False(result.Succeeded);
        Assert.Contains("não respondeu", result.Message, StringComparison.Ordinal);
    }

    /// <summary>Aceita conexões, guarda os bytes e responde à consulta de status quando configurado.</summary>
    private sealed class LoopbackPrinter : IDisposable
    {
        private static readonly byte[] StatusCommand = [0x01, (byte)'A'];

        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly TaskCompletionSource<byte[]> _firstJob = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly string? _reply;

        public LoopbackPrinter(string? reply)
        {
            _reply = reply;
            _listener.Start();
            _ = AcceptAsync();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public Task<byte[]> WaitForDataAsync(CancellationToken cancellationToken) =>
            _firstJob.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Dispose();
            _stop.Dispose();
        }

        private async Task AcceptAsync()
        {
            try
            {
                while (true)
                {
                    using var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                    await ReceiveAsync(client.GetStream());
                }
            }
            catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException or SocketException or IOException)
            {
                // O teste terminou.
            }
        }

        private async Task ReceiveAsync(NetworkStream stream)
        {
            var received = new MemoryStream();
            var buffer = new byte[8192];
            int count;
            while ((count = await stream.ReadAsync(buffer, _stop.Token)) > 0)
            {
                received.Write(buffer, 0, count);
                if (_reply is not null && received.ToArray().AsSpan().EndsWith(StatusCommand))
                {
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(_reply), _stop.Token);
                }
            }

            if (received.Length > StatusCommand.Length)
            {
                _firstJob.TrySetResult(received.ToArray());
            }
        }
    }
}
