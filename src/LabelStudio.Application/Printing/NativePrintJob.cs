namespace LabelStudio.Application.Printing;

/// <summary>Sequência de comandos pronta para ser transmitida.</summary>
public sealed record NativePrintJob
{
    /// <summary>Bytes enviados à impressora.</summary>
    public required byte[] Data { get; init; }

    /// <summary>Versão legível dos mesmos comandos, com os dados binários resumidos.</summary>
    public required string Listing { get; init; }
}
