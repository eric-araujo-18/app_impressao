using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.UnitTests.Support;
using ZXing;
using ZXing.Common;

namespace LabelStudio.UnitTests.Barcodes;

/// <summary>
/// Lê de volta os códigos a partir da imagem de 1 bit que vai para a impressora. Não substitui o teste com leitor e papel,
/// mas garante que largura dos módulos, zonas de silêncio e números não estragam o símbolo.
/// </summary>
public sealed class BarcodeReadabilityTests
{
    public static TheoryData<BarcodeSymbology, string, int> Cases
    {
        get
        {
            var cases = new TheoryData<BarcodeSymbology, string, int>();
            foreach (var dpi in new[] { 203, 300 })
            {
                cases.Add(BarcodeSymbology.Code128, "CAM-001/Azul", dpi);
                cases.Add(BarcodeSymbology.Code128, "1234567890", dpi);
                cases.Add(BarcodeSymbology.Code39, "PROD-39", dpi);
                cases.Add(BarcodeSymbology.Ean13, "5901234123457", dpi);
                cases.Add(BarcodeSymbology.Ean8, "96385074", dpi);
                cases.Add(BarcodeSymbology.UpcA, "036000291452", dpi);
            }

            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Imagem_da_etiqueta_e_lida_de_volta(BarcodeSymbology symbology, string value, int dpi)
    {
        var document = CreateDocument(symbology, value);
        Assert.Equal(value, Read(Engine.Render(document, PrintResolution.FromDpi(dpi)), symbology));
    }

    [Theory]
    [InlineData(LabelOrientation.Rotated90)]
    [InlineData(LabelOrientation.Rotated180)]
    [InlineData(LabelOrientation.Rotated270)]
    public void Codigo_continua_legivel_na_etiqueta_girada(LabelOrientation orientation)
    {
        var upright = CreateDocument(BarcodeSymbology.Ean13, "5901234123457");
        var size = orientation == LabelOrientation.Rotated180 ? upright.LabelSize : upright.LabelSize.Swap();
        var bitmap = Engine.Render(upright with { LabelSize = size, Orientation = orientation });
        var undo = orientation switch
        {
            LabelOrientation.Rotated90 => LabelOrientation.Rotated270,
            LabelOrientation.Rotated270 => LabelOrientation.Rotated90,
            _ => orientation,
        };
        Assert.Equal("5901234123457", Read(bitmap.Rotate(undo), BarcodeSymbology.Ean13));
    }

    private static LabelDocument CreateDocument(BarcodeSymbology symbology, string value) => new()
    {
        LabelSize = new SizeMm(60, 25),
        Elements = [Documents.Barcode(new RectMm(3, 3, 54, 18), symbology)],
        Contents = [new LabelContent { Barcode = value }],
    };

    private static string? Read(MonochromeBitmap bitmap, BarcodeSymbology symbology)
    {
        // Ampliação em número inteiro apenas para dar ao leitor uma imagem do tamanho de uma foto.
        const int Scale = 3;
        var width = bitmap.Width * Scale;
        var height = bitmap.Height * Scale;
        var luminance = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                luminance[(y * width) + x] = bitmap[x / Scale, y / Scale] ? (byte)0 : (byte)255;
            }
        }

        var format = symbology switch
        {
            BarcodeSymbology.Code39 => BarcodeFormat.CODE_39,
            BarcodeSymbology.Ean13 => BarcodeFormat.EAN_13,
            BarcodeSymbology.Ean8 => BarcodeFormat.EAN_8,
            BarcodeSymbology.UpcA => BarcodeFormat.UPC_A,
            _ => BarcodeFormat.CODE_128,
        };
        var reader = new MultiFormatReader
        {
            Hints = new Dictionary<DecodeHintType, object>
            {
                [DecodeHintType.POSSIBLE_FORMATS] = new List<BarcodeFormat> { format },
                [DecodeHintType.TRY_HARDER] = true,
            },
        };
        var source = new RGBLuminanceSource(luminance, width, height, RGBLuminanceSource.BitmapFormat.Gray8);
        return reader.decode(new BinaryBitmap(new HybridBinarizer(source)))?.Text;
    }
}
