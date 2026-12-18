using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Desktop.Services;
using LabelStudio.Desktop.ViewModels;
using LabelStudio.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace LabelStudio.Desktop;

/// <summary>Recursos da interface e composição do LabelStudio. A abertura e o encerramento são os comuns da solução.</summary>
public partial class App : DesktopApplication
{
    protected override string AppName => SingleInstance.LabelStudio;

    protected override ServiceProvider CreateServices(IDataLocation location) => DesktopServices.Create(location);

    protected override ShellViewModelBase GetShell(IServiceProvider services) => services.GetRequiredService<ShellViewModel>();

    protected override Task SaveBeforeClosingAsync(IServiceProvider services) => services.GetRequiredService<DraftKeeper>().SaveAsync();
}
