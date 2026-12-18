using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;
using StockManager.Desktop.ViewModels;

namespace StockManager.Desktop;

/// <summary>Recursos da interface e composição do StockManager. A abertura e o encerramento são os comuns da solução.</summary>
public partial class App : DesktopApplication
{
    protected override string AppName => SingleInstance.StockManager;

    protected override ServiceProvider CreateServices(IDataLocation location) => StoreServices.Create(location);

    protected override ShellViewModelBase GetShell(IServiceProvider services) => services.GetRequiredService<ShellViewModel>();
}
