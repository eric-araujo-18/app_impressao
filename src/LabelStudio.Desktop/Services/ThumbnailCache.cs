using System.Windows.Media;
using System.Windows.Media.Imaging;
using LabelStudio.Domain.Entities;
using LabelStudio.Rendering.Preview;

namespace LabelStudio.Desktop.Services;

/// <summary>Miniaturas dos modelos, geradas fora da linha da interface e refeitas somente quando o modelo muda.</summary>
public sealed class ThumbnailCache(LabelThumbnailRenderer renderer)
{
    /// <summary>O dobro do tamanho exibido, para telas com escala de até 200%.</summary>
    private const int Width = 440;
    private const int Height = 300;

    private readonly Dictionary<int, (DateTime Version, ImageSource Image)> _images = [];

    public async Task<ImageSource> GetAsync(LabelTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (_images.TryGetValue(template.Id, out var cached) && cached.Version == template.UpdatedAtUtc)
        {
            return cached.Image;
        }

        var document = template.ToDocument();
        var png = await Task.Run(() => renderer.RenderPng(document, Width, Height));
        var image = Decode(png);
        _images[template.Id] = (template.UpdatedAtUtc, image);
        return image;
    }

    private static BitmapImage Decode(byte[] png)
    {
        using var stream = new MemoryStream(png);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }
}
