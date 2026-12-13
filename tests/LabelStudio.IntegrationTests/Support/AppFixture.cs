using LabelStudio.Application;
using LabelStudio.Barcode;
using LabelStudio.Infrastructure;
using LabelStudio.Infrastructure.Storage;
using LabelStudio.Rendering;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace LabelStudio.IntegrationTests.Support;

/// <summary>Aplicação completa, sem a interface, em uma pasta de dados temporária.</summary>
internal sealed class AppFixture : IDisposable
{
    private readonly bool _ownsDirectory;
    private readonly ServiceProvider _services;

    public AppFixture(string? directory = null)
    {
        _ownsDirectory = directory is null;
        BaseDirectory = directory ?? Path.Combine(Path.GetTempPath(), "LabelStudio.Testes", Guid.NewGuid().ToString("N"));
        Location = new DataLocation(BaseDirectory);
        _services = new ServiceCollection()
            .AddLabelStudioApplication()
            .AddLabelStudioBarcode()
            .AddLabelStudioRendering()
            .AddLabelStudioInfrastructure(Location)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    public string BaseDirectory { get; }

    public DataLocation Location { get; }

    public static CancellationToken Token => TestContext.Current.CancellationToken;

    public T Get<T>()
        where T : notnull => _services.GetRequiredService<T>();

    public void Dispose()
    {
        _services.Dispose();
        SqliteConnection.ClearAllPools();
        if (_ownsDirectory && Directory.Exists(BaseDirectory))
        {
            Directory.Delete(BaseDirectory, recursive: true);
        }
    }
}
