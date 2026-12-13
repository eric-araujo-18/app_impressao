using System.Buffers.Binary;
using System.IO.Compression;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Rendering.Preview;

/// <summary>
/// Grava PNG em 1 bit com a resolução física (bloco pHYs), recurso que o codificador do Skia não oferece. Assim o arquivo
/// abre em tamanho real em programas que respeitam a resolução.
/// </summary>
internal static class PngWriter
{
    private static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly uint[] CrcTable = CreateCrcTable();

    public static byte[] Write(MonochromeBitmap bitmap, PrintResolution resolution)
    {
        using var output = new MemoryStream();
        output.Write(Signature);

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, bitmap.Width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), bitmap.Height);
        header[8] = 1; // 1 bit por ponto; os demais campos zero indicam tons de cinza, sem entrelaçamento.
        WriteChunk(output, "IHDR"u8, header);

        var density = new byte[9];
        var dotsPerMeter = (int)Math.Round(resolution.DotsPerMillimeter * 1000);
        BinaryPrimitives.WriteInt32BigEndian(density, dotsPerMeter);
        BinaryPrimitives.WriteInt32BigEndian(density.AsSpan(4), dotsPerMeter);
        density[8] = 1; // Unidade: metro.
        WriteChunk(output, "pHYs"u8, density);

        WriteChunk(output, "IDAT"u8, Compress(bitmap));
        WriteChunk(output, "IEND"u8, []);
        return output.ToArray();
    }

    private static byte[] Compress(MonochromeBitmap bitmap)
    {
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            var line = new byte[bitmap.Stride + 1];
            for (var y = 0; y < bitmap.Height; y++)
            {
                var row = bitmap.GetRow(y);
                for (var index = 0; index < row.Length; index++)
                {
                    line[index + 1] = (byte)~row[index]; // No PNG em tons de cinza, 1 é branco.
                }

                zlib.Write(line);
            }
        }

        return compressed.ToArray();
    }

    private static void WriteChunk(MemoryStream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        output.Write(number);
        output.Write(type);
        output.Write(data);
        BinaryPrimitives.WriteUInt32BigEndian(number, ~UpdateCrc(UpdateCrc(uint.MaxValue, type), data));
        output.Write(number);
    }

    private static uint UpdateCrc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var value in data)
        {
            crc = CrcTable[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        return crc;
    }

    private static uint[] CreateCrcTable()
    {
        var table = new uint[256];
        for (var index = 0u; index < table.Length; index++)
        {
            var value = index;
            for (var bit = 0; bit < 8; bit++)
            {
                value = (value & 1) == 1 ? 0xEDB88320u ^ (value >> 1) : value >> 1;
            }

            table[index] = value;
        }

        return table;
    }
}
