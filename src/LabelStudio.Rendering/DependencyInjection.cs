using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Rendering.Canvas;
using LabelStudio.Rendering.Fonts;
using LabelStudio.Rendering.Layout;
using LabelStudio.Rendering.Preview;
using Microsoft.Extensions.DependencyInjection;

namespace LabelStudio.Rendering;

/// <summary>Registro do motor de renderização.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddLabelStudioRendering(this IServiceCollection services)
    {
        services.AddSingleton<FontProvider>();
        services.AddSingleton<IFontCatalog>(provider => provider.GetRequiredService<FontProvider>());
        services.AddSingleton<ILabelLayoutEngine, LabelLayoutEngine>();
        services.AddSingleton<ScenePainter>();
        services.AddSingleton<ILabelRasterizer, LabelRasterizer>();
        services.AddSingleton<ILabelImageWriter, LabelImageWriter>();
        services.AddSingleton<LabelThumbnailRenderer>();
        return services;
    }
}
