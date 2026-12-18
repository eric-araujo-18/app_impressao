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

    /// <param name="directory">Pasta de dados existente; nulo cria uma temporária, apagada no fim.</param>
    /// <param name="application">Qual aplicativo está sendo simulado.</param>
    /// <param name="clock">Relógio controlado pelo teste; nulo usa o do computador.</param>
    public AppFixture(string? directory = null, string application = SingleInstance.LabelStudio, TimeProvider? clock = null)
    {
        _ownsDirectory = directory is null;
        BaseDirectory = directory ?? Path.Combine(Path.GetTempPath(), "LabelStudio.Testes", Guid.NewGuid().ToString("N"));
        Location = new DataLocation(BaseDirectory);
        _services = new ServiceCollection()
            .AddSingleton(clock ?? TimeProvider.System)
            .AddLabelStudioApplication()
            .AddLabelStudioBarcode()
            .AddLabelStudioRendering()
            .AddLabelStudioInfrastructure(Location, application)
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }

    public string BaseDirectory { get; }

    public DataLocation Location { get; }

    public static CancellationToken Token => TestContext.Current.CancellationToken;

    public T Get<T>()
        where T : notnull => _services.GetRequiredService<T>();

    /// <summary>Encerra o aplicativo e deixa a pasta de dados, como faz o usuário antes de abrir de novo.</summary>
    public void Close()
    {
        _services.Dispose();
        SqliteConnection.ClearAllPools();
    }

    public void Dispose()
    {
        Close();
        if (_ownsDirectory && Directory.Exists(BaseDirectory))
        {
            Directory.Delete(BaseDirectory, recursive: true);
        }
    }
}
