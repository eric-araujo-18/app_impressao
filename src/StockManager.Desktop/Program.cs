namespace StockManager.Desktop;

/// <summary>
/// Ponto de entrada. A abertura é pedida aqui, e não dentro de <see cref="App"/>, para que os testes de interface possam carregar os
/// recursos do aplicativo sem abrir dados nem janelas.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main()
    {
        var application = new App();
        application.InitializeComponent();
        application.Startup += (_, e) => application.Open(e.Args);
        return application.Run();
    }
}
