using LabelStudio.Application.Printing;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Application.Interfaces.Printing;

/// <summary>Falha de comunicação com mensagem pronta para o usuário; o detalhe técnico fica na exceção interna.</summary>
public sealed class PrinterCommunicationException : Exception
{
    public PrinterCommunicationException()
    {
    }

    public PrinterCommunicationException(string message)
        : base(message)
    {
    }

    public PrinterCommunicationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Entrega bytes a uma impressora por um tipo de conexão.</summary>
public interface IPrintTransport
{
    PrinterConnectionKind Kind { get; }

    /// <summary>Indica se a conexão permite ler respostas da impressora.</summary>
    bool CanReceive { get; }

    /// <summary>Transmite os dados e informa até onde eles comprovadamente chegaram.</summary>
    /// <exception cref="PrinterCommunicationException">A impressora não pôde ser alcançada.</exception>
    Task<PrintResult> SendAsync(
        PrinterConfiguration printer,
        string jobName,
        ReadOnlyMemory<byte> data,
        CancellationToken cancellationToken = default);

    /// <summary>Envia um comando e aguarda a resposta; devolve vazio quando nada é respondido no prazo.</summary>
    Task<byte[]> QueryAsync(
        PrinterConfiguration printer,
        ReadOnlyMemory<byte> command,
        TimeSpan timeout,
        CancellationToken cancellationToken = default);
}
