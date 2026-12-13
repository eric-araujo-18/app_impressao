using LabelStudio.Application.Interfaces.Barcodes;
using LabelStudio.Barcode.Generators;
using Microsoft.Extensions.DependencyInjection;

namespace LabelStudio.Barcode;

/// <summary>Registro da geração de códigos de barras.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddLabelStudioBarcode(this IServiceCollection services) =>
        services.AddSingleton<IBarcodeEncoder, ZxingBarcodeEncoder>();
}
