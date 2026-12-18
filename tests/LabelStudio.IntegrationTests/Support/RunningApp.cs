using LabelStudio.Desktop;
using LabelStudio.Desktop.Services;
using LabelStudio.Desktop.ViewModels;
using LabelStudio.Domain.Entities;
using LabelStudio.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace LabelStudio.IntegrationTests.Support;

/// <summary>O LabelStudio aberto. Use somente na linha da interface.</summary>
internal sealed class RunningApp : RunningWindow
{
    private RunningApp(ServiceProvider services, VirtualEquipment equipment, DataLocation location)
        : base(services, services.GetRequiredService<ShellViewModel>())
    {
        Equipment = equipment;
        Location = location;
    }

    public new ShellViewModel Shell => (ShellViewModel)base.Shell;

    public VirtualEquipment Equipment { get; }

    public DataLocation Location { get; }

    public EditorViewModel Editor => Get<EditorViewModel>();

    public static async Task<RunningApp> StartAsync(string directory, Action<VirtualEquipment>? prepare = null)
    {
        var equipment = new VirtualEquipment();
        prepare?.Invoke(equipment);
        var location = new DataLocation(directory);
        var app = new RunningApp(DesktopServices.Create(location, equipment.Install), equipment, location);
        await app.OpenAsync();
        return app;
    }

    /// <summary>Espera a conferência da etiqueta, que começa um instante depois da última alteração.</summary>
    public async Task CheckedAsync()
    {
        await Task.Delay(300);
        await IdleAsync();
    }

    public override async Task CloseAsync()
    {
        // Como no encerramento normal: o rascunho é gravado antes de os serviços serem liberados.
        await Task.Run(Get<DraftKeeper>().SaveAsync);
        await CheckedAsync();
        await base.CloseAsync();
    }
}

/// <summary>Produtos usados nos testes de interface.</summary>
internal static class SampleProducts
{
    public static Product Shirt => new() { Name = "Camiseta básica", Code = "CAM-001", Price = 59.90m, Size = "M", Color = "Azul", Barcode = "7891234567895" };

    public static Product Pants => new() { Name = "Calça jeans reta", Code = "CAL-010", Price = 189.90m, Size = "42", Color = "Preta", Barcode = "7891000315507" };

    public static Product Belt => new() { Name = "Cinto de couro", Code = "CIN-003", Price = 129m, Size = "95 cm", Color = "Marrom" };
}
