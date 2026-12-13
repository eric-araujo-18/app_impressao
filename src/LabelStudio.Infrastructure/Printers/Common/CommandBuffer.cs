using System.Globalization;
using System.Text;

namespace LabelStudio.Infrastructure.Printers.Common;

/// <summary>
/// Acumula os bytes de um trabalho e, em paralelo, uma listagem legível em que controles aparecem por extenso e dados
/// binários são resumidos.
/// </summary>
internal sealed class CommandBuffer(string lineEnding) : IDisposable
{
    /// <summary>Trabalhos grandes repetem a mesma estrutura: a listagem mostra o início e informa o restante.</summary>
    private const int MaxListingLength = 60_000;

    private readonly MemoryStream _data = new();
    private readonly StringBuilder _listing = new();
    private bool _isListingTruncated;

    public string Listing => _isListingTruncated
        ? _listing + Environment.NewLine + $"… listagem resumida; o trabalho completo tem {_data.Length.ToString("N0", CultureInfo.GetCultureInfo("pt-BR"))} bytes."
        : _listing.ToString();

    /// <summary>Acrescenta um comando em ASCII seguido do fim de linha da linguagem.</summary>
    public CommandBuffer Line(string command)
    {
        WriteAscii(command + lineEnding);
        List(command + Environment.NewLine);
        return this;
    }

    /// <summary>Acrescenta um comando formatado com números no padrão invariante.</summary>
    public CommandBuffer Line(FormattableString command) => Line(FormattableString.Invariant(command));

    /// <summary>Acrescenta um cabeçalho em ASCII, dados binários e um encerramento, formando um único comando.</summary>
    public CommandBuffer Binary(string header, ReadOnlySpan<byte> data, string trailer)
    {
        WriteAscii(header);
        _data.Write(data);
        WriteAscii(trailer + lineEnding);
        List($"{header}[{data.Length} bytes de imagem]{trailer}{Environment.NewLine}");
        return this;
    }

    /// <summary>Acrescenta dados já convertidos em texto, resumidos na listagem.</summary>
    public CommandBuffer Text(string header, string data, string trailer)
    {
        WriteAscii(header + data + trailer + lineEnding);
        List($"{header}[{data.Length} caracteres de imagem]{trailer}{Environment.NewLine}");
        return this;
    }

    public byte[] ToArray() => _data.ToArray();

    public void Dispose() => _data.Dispose();

    private void WriteAscii(string text)
    {
        var bytes = Encoding.ASCII.GetBytes(text);
        _data.Write(bytes);
    }

    private void List(string text)
    {
        if (_listing.Length > MaxListingLength)
        {
            _isListingTruncated = true;
            return;
        }

        foreach (var character in text)
        {
            switch (character)
            {
                case '\x01':
                    _listing.Append("<SOH>");
                    break;
                case '\x02':
                    _listing.Append("<STX>");
                    break;
                default:
                    _listing.Append(character);
                    break;
            }
        }
    }
}
