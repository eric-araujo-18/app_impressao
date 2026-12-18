using StockManager.Desktop;

namespace StockManager.IntegrationTests.Support;

/// <summary>Testes que abrem a interface. Rodam um de cada vez, pois o WPF aceita um único aplicativo por processo.</summary>
[CollectionDefinition(Name)]
public sealed class InterfaceGroup : ICollectionFixture<StoreHost>
{
    public const string Name = "Interface";
}

/// <summary>Interface do StockManager.</summary>
public sealed class StoreHost : InterfaceThread
{
    /// <summary>Abre o aplicativo em uma pasta de dados nova, executa o teste e fecha tudo.</summary>
    internal async Task RunAsync(Func<RunningStore, Task> test)
    {
        using var folder = new TemporaryFolder();
        await RunAsync(folder, test);
    }

    /// <summary>Abre o aplicativo em uma pasta já existente, como em uma nova execução.</summary>
    internal Task RunAsync(TemporaryFolder folder, Func<RunningStore, Task> test) => RunAsync(() => RunningStore.StartAsync(folder.Path), test);

    protected override System.Windows.Application CreateApplication()
    {
        var application = new App();
        application.InitializeComponent();
        return application;
    }
}
