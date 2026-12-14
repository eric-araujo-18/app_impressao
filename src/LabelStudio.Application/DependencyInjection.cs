using LabelStudio.Application.Editing;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Services;
using LabelStudio.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LabelStudio.Application;

/// <summary>Registro dos serviços da camada de aplicação.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddLabelStudioApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<IProductService, ProductService>();
        services.AddSingleton<ITemplateService, TemplateService>();
        services.AddSingleton<IPrinterConfigurationService, PrinterConfigurationService>();
        services.AddSingleton<IPrintHistoryService, PrintHistoryService>();
        services.AddSingleton<IPrinterService, PrinterService>();

        // Há uma única etiqueta em edição, compartilhada por todas as telas.
        services.AddSingleton<LabelEditingSession>();

        services.AddTransient<StartupUseCase>();
        services.AddTransient<GetDashboardUseCase>();
        services.AddTransient<PrintTestLabelUseCase>();
        services.AddTransient<ExportLabelUseCase>();
        services.AddTransient<TemplateFileUseCase>();
        return services;
    }
}
