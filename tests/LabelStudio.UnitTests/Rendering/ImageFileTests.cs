using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Presets;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Rendering.Canvas;
using LabelStudio.Rendering.Preview;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Rendering;

public sealed partial class ImageFileTests
{
    private static readonly LabelImageWriter Writer = new(new ScenePainter(Engine.Fonts));

    [Theory]
    [InlineData(203, 8000)]
    [InlineData(300, 11811)]
    public void PNG_guarda_os_mesmos_pontos_e_a_resolucao_fisica(int dpi, uint expectedDotsPerMeter)
    {
        var resolution = PrintResolution.FromDpi(dpi);
        var bitmap = Engine.Render(Documents.Simple(), resolution);
        var chunks = ReadChunks(Writer.WritePng(bitmap, resolution));

        var header = chunks["IHDR"];
        Assert.Equal(bitmap.Width, BinaryPrimitives.ReadInt32BigEndian(header));
        Assert.Equal(bitmap.Height, BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(4)));
        Assert.Equal(1, header[8]);
        Assert.Equal(expectedDotsPerMeter, BinaryPrimitives.ReadUInt32BigEndian(chunks["pHYs"]));
        Assert.True(bitmap.HasSameContent(Decode(chunks["IDAT"], bitmap.Width, bitmap.Height)));
    }

    [Fact]
    public void PDF_tem_uma_pagina_em_tamanho_real_por_formulario()
    {
        var document = Documents.Simple(new CompositionSettings { Count = 2, SpacingMm = 2 });
        var scene = Engine.Layout.LayoutForms(document, PrintResolution.Dpi203);
        using var stream = new MemoryStream();
        Writer.WritePdf(scene, stream);

        // 102 × 30 mm em pontos tipográficos (1/72 pol.).
        var box = Assert.Single(MediaBox().Matches(Encoding.Latin1.GetString(stream.ToArray())));
        Assert.Equal(102 / 25.4 * 72, double.Parse(box.Groups[1].Value, CultureInfo.InvariantCulture), 0.5);
        Assert.Equal(30 / 25.4 * 72, double.Parse(box.Groups[2].Value, CultureInfo.InvariantCulture), 0.5);
    }

    [Fact]
    public void Miniaturas_dos_modelos_respeitam_o_tamanho_pedido()
    {
        var renderer = new LabelThumbnailRenderer(Engine.Layout, new ScenePainter(Engine.Fonts));
        foreach (var template in DefaultTemplates.Create())
        {
            var header = ReadChunks(renderer.RenderPng(template.ToDocument(), 320, 200))["IHDR"];
            Assert.InRange(BinaryPrimitives.ReadInt32BigEndian(header), 1, 320);
            Assert.InRange(BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(4)), 1, 200);
        }
    }

    [GeneratedRegex(@"/MediaBox\s*\[0 0 ([\d.]+) ([\d.]+)\]")]
    private static partial Regex MediaBox();

    private static Dictionary<string, byte[]> ReadChunks(byte[] png)
    {
        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A], png[..8]);
        var chunks = new Dictionary<string, byte[]>();
        for (var position = 8; position < png.Length;)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(position));
            var type = Encoding.ASCII.GetString(png, position + 4, 4);
            var data = png.AsSpan(position + 8, length).ToArray();
            chunks[type] = chunks.TryGetValue(type, out var previous) ? [.. previous, .. data] : data;
            position += length + 12;
        }

        return chunks;
    }

    private static MonochromeBitmap Decode(byte[] compressed, int width, int height)
    {
        using var zlib = new ZLibStream(new MemoryStream(compressed), CompressionMode.Decompress);
        using var output = new MemoryStream();
        zlib.CopyTo(output);
        var data = output.ToArray();
        var bitmap = new MonochromeBitmap(width, height);
        for (var y = 0; y < height; y++)
        {
            var row = y * (bitmap.Stride + 1);
            Assert.Equal(0, data[row]);
            for (var x = 0; x < width; x++)
            {
                // Em escala de cinza de 1 bit, zero é preto.
                bitmap[x, y] = ((data[row + 1 + (x >> 3)] >> (7 - (x & 7))) & 1) == 0;
            }
        }

        return bitmap;
    }
}
