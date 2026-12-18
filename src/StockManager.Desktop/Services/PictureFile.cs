using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace StockManager.Desktop.Services;

/// <summary>Fotos de produtos e logotipo: leitura do arquivo escolhido, redução e apresentação.</summary>
public static class PictureFile
{
    /// <summary>Suficiente para a tela e pequeno o bastante para não pesar no banco nem nas cópias de segurança.</summary>
    private const double MaxSide = 900;

    private const int JpegQuality = 85;
    private const string OrientationQuery = "System.Photo.Orientation";

    public static FileFilter Filter { get; } = new("Imagens", ".jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff;*.webp");

    /// <summary>Lê, gira conforme a câmera indicou e reduz uma imagem.</summary>
    /// <returns>O conteúdo a guardar, ou nulo quando o arquivo não é uma imagem que o Windows saiba abrir.</returns>
    public static byte[]? Read(string file)
    {
        try
        {
            using var stream = File.OpenRead(file);
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            var isTransparent = HasTransparency(frame.Format);
            var picture = new FormatConvertedBitmap(frame, isTransparent ? PixelFormats.Bgra32 : PixelFormats.Bgr24, null, 0);
            var scale = Math.Min(1, MaxSide / Math.Max(frame.PixelWidth, frame.PixelHeight));
            var transform = new TransformGroup { Children = { new ScaleTransform(scale, scale), new RotateTransform(GetRotation(frame)) } };

            // Só o PNG mantém o fundo transparente, comum em logotipos; para fotos o JPEG é muito menor.
            BitmapEncoder encoder = isTransparent ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = JpegQuality };
            encoder.Frames.Add(BitmapFrame.Create(new TransformedBitmap(picture, transform)));
            using var output = new MemoryStream();
            encoder.Save(output);
            return output.ToArray();
        }
        catch (Exception exception) when (IsUnreadable(exception))
        {
            return null;
        }
    }

    /// <summary>Imagem pronta para a tela; nula quando não há conteúdo ou ele está danificado.</summary>
    public static ImageSource? Load(byte[]? content)
    {
        if (content is not { Length: > 0 })
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream(content);
            var image = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            image.Freeze();
            return image;
        }
        catch (Exception exception) when (IsUnreadable(exception))
        {
            return null;
        }
    }

    private static bool IsUnreadable(Exception exception) =>
        exception is NotSupportedException or FileFormatException or ArgumentException or OverflowException or InvalidOperationException or COMException;

    private static bool HasTransparency(PixelFormat format) =>
        format == PixelFormats.Bgra32
        || format == PixelFormats.Pbgra32
        || format == PixelFormats.Rgba64
        || format == PixelFormats.Prgba64
        || format == PixelFormats.Indexed8;

    /// <summary>Celulares gravam a foto deitada e anotam quanto ela deve ser girada.</summary>
    private static double GetRotation(BitmapFrame frame)
    {
        try
        {
            return frame.Metadata is BitmapMetadata metadata && metadata.GetQuery(OrientationQuery) is ushort orientation
                ? orientation switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 }
                : 0;
        }
        catch (Exception exception) when (IsUnreadable(exception))
        {
            // Formatos como o BMP não têm essa anotação.
            return 0;
        }
    }
}
