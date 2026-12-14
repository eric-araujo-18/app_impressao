using LabelStudio.Application;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Barcode;
using LabelStudio.Desktop.Services;
using LabelStudio.Desktop.ViewModels;
using LabelStudio.Desktop.ViewModels.Editor;
using LabelStudio.Infrastructure;
using LabelStudio.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace LabelStudio.Desktop;

/// <summary>Composição do aplicativo: todas as camadas mais os serviços e as telas da interface.</summary>
public static class DesktopServices
{
    /// <param name="location">Pasta de dados.</param>
    /// <param name="replace">Troca serviços antes da montagem; usado pelos testes no lugar de impressoras e janelas do Windows.</param>
    public static ServiceProvider Create(IDataLocation location, Action<IServiceCollection>? replace = null)
    {
        var services = new ServiceCollection()
            .AddLabelStudioApplication()
            .AddLabelStudioBarcode()
            .AddLabelStudioRendering()
            .AddLabelStudioInfrastructure(location)
            .AddUserInterface();
        replace?.Invoke(services);
        return services.BuildServiceProvider();
    }

    private static IServiceCollection AddUserInterface(this IServiceCollection services)
    {
        services.AddSingleton<ThemeService>();
        services.AddSingleton<DialogService>();
        services.AddSingleton<IFilePicker, FilePicker>();
        services.AddSingleton<NotificationService>();
        services.AddSingleton<NavigationService>();
        services.AddSingleton<AppLifetime>();
        services.AddSingleton<ErrorReporter>();
        services.AddSingleton<EditorLoader>();
        services.AddSingleton<DraftKeeper>();
        services.AddSingleton<PrinterSelection>();
        services.AddSingleton<PrintCoordinator>();
        services.AddSingleton<ThumbnailCache>();

        // As telas são únicas: voltar a uma delas mantém o que o usuário estava fazendo.
        services.AddSingleton<ShellViewModel>();
        services.AddSingleton<HomeViewModel>();
        services.AddSingleton<EditorViewModel>();
        services.AddSingleton<CanvasViewModel>();
        services.AddSingleton<ContentPanelViewModel>();
        services.AddSingleton<LabelPanelViewModel>();
        services.AddSingleton<ElementPanelViewModel>();
        services.AddSingleton<EditorPrintViewModel>();
        services.AddSingleton<ProductsViewModel>();
        services.AddSingleton<TemplatesViewModel>();
        services.AddSingleton<HistoryViewModel>();
        services.AddSingleton<PrintersViewModel>();
        services.AddSingleton<SettingsViewModel>();
        return services;
    }
}
