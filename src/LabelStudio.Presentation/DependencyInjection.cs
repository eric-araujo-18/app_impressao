using LabelStudio.Presentation.Services;
using LabelStudio.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace LabelStudio.Presentation;

/// <summary>Registro dos serviços de interface comuns aos aplicativos.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddPresentation(this IServiceCollection services)
    {
        services.AddSingleton<ThemeService>();
        services.AddSingleton<DialogService>();
        services.AddSingleton<IFilePicker, FilePicker>();
        services.AddSingleton<NotificationService>();
        services.AddSingleton<NavigationService>();
        services.AddSingleton<AppLifetime>();
        services.AddSingleton<ErrorReporter>();
        services.AddSingleton<AccessGuard>();
        services.AddSingleton<ShellContext>();
        return services;
    }
}
