using LabelStudio.Application.Interfaces.Barcodes;
using LabelStudio.Application.Scenes;
using LabelStudio.Barcode.Validators;
using LabelStudio.Domain.Enums;
using ZXing;
using ZXing.OneD;

namespace LabelStudio.Barcode.Generators;

/// <summary>Codifica valores com o ZXing.Net e devolve os módulos, sem tamanho físico nem imagem.</summary>
public sealed class ZxingBarcodeEncoder : IBarcodeEncoder
{
    private const int Ean13Length = 13;

    public BarcodeValidation Validate(BarcodeSymbology symbology, string value) =>
        BarcodeValueValidator.Validate(Resolve(symbology, value), value);

    public BarcodeEncodingResult Encode(BarcodeSymbology symbology, string value)
    {
        var resolved = Resolve(symbology, value);
        var validation = BarcodeValueValidator.Validate(resolved, value);
        return validation.IsValid
            ? new BarcodeEncodingResult(CreateSymbol(resolved, validation.NormalizedValue), validation)
            : new BarcodeEncodingResult(null, validation);
    }

    /// <remarks>
    /// Só o EAN-13 é reconhecido sozinho: códigos internos de 8 ou 12 números passam por acaso na verificação de EAN-8 e
    /// UPC-A em um a cada dez casos, e etiquetas do mesmo lote sairiam em formatos diferentes.
    /// </remarks>
    public BarcodeSymbology Resolve(BarcodeSymbology symbology, string value)
    {
        if (symbology != BarcodeSymbology.Automatic)
        {
            return symbology;
        }

        var text = (value ?? string.Empty).Trim();
        return text.Length == Ean13Length && GtinCheckDigit.IsValid(text) ? BarcodeSymbology.Ean13 : BarcodeSymbology.Code128;
    }

    private static BarcodeSymbol CreateSymbol(BarcodeSymbology symbology, string value)
    {
        switch (symbology)
        {
            case BarcodeSymbology.Code128:
                var modules = Encode(new Code128Writer(), BarcodeFormat.CODE_128, value);
                return new BarcodeSymbol(symbology, value, modules, 10, 10) { Codewords = Code128CodewordReader.Read(modules) };
            case BarcodeSymbology.Code39:
                return new BarcodeSymbol(symbology, value, Encode(new Code39Writer(), BarcodeFormat.CODE_39, value), 10, 10);
            case BarcodeSymbology.Ean13:
                return new BarcodeSymbol(symbology, value, Encode(new EAN13Writer(), BarcodeFormat.EAN_13, value), 11, 7);
            case BarcodeSymbology.Ean8:
                return new BarcodeSymbol(symbology, value, Encode(new EAN8Writer(), BarcodeFormat.EAN_8, value), 7, 7);
            case BarcodeSymbology.UpcA:
                return new BarcodeSymbol(symbology, value, Encode(new UPCAWriter(), BarcodeFormat.UPC_A, value), 9, 9);
            default:
                throw new ArgumentOutOfRangeException(nameof(symbology), symbology, "Simbologia não suportada.");
        }
    }

    /// <summary>Largura zero e margem zero fazem o ZXing devolver exatamente um ponto por módulo.</summary>
    private static bool[] Encode(Writer writer, BarcodeFormat format, string value)
    {
        var hints = new Dictionary<EncodeHintType, object> { [EncodeHintType.MARGIN] = 0 };
        var matrix = writer.encode(value, format, 0, 1, hints);
        var modules = new bool[matrix.Width];
        for (var index = 0; index < modules.Length; index++)
        {
            modules[index] = matrix[index, 0];
        }

        return modules;
    }
}
