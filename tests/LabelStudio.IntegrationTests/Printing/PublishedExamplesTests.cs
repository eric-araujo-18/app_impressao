using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Printing;
using LabelStudio.Application.UseCases;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Printers.Elgin;
using LabelStudio.IntegrationTests.Support;

namespace LabelStudio.IntegrationTests.Printing;

/// <summary>Os modelos de docs/exemplos precisam continuar importáveis e prontos para a Elgin L42 Pro Full.</summary>
public sealed class PublishedExamplesTests : IAsyncLifetime
{
    private readonly AppFixture _app = new();

    public static TheoryData<string> Files =>
        [.. Directory.EnumerateFiles(GetExamplesFolder(), "*" + TemplateFileUseCase.FileExtension).Select(file => Path.GetFileName(file))];

    public async ValueTask InitializeAsync() => await _app.Get<StartupUseCase>().ExecuteAsync(AppFixture.Token);

    public ValueTask DisposeAsync()
    {
        _app.Dispose();
        return ValueTask.CompletedTask;
    }

    [Theory]
    [MemberData(nameof(Files))]
    public async Task Modelo_de_exemplo_e_importado_e_cabe_na_elgin(string file)
    {
        var imported = await _app.Get<TemplateFileUseCase>().ImportAsync(Path.Combine(GetExamplesFolder(), file), AppFixture.Token);
        Assert.True(imported.Succeeded, imported.ErrorMessage);

        var content = new LabelContent
        {
            StoreName = "Loja Exemplo",
            ProductName = "Camiseta básica",
            ProductCode = "CAM-001",
            Price = 59.9m,
            Size = "M",
            Color = "Azul",
            Barcode = "7891234567895",
        };
        var printer = new PrinterConfiguration
        {
            Name = "Elgin",
            ProfileId = ElginL42ProFull.ProfileId,
            ConnectionKind = PrinterConnectionKind.Tcp,
            Host = "192.0.2.1",
            Language = PrinterLanguage.Zpl,
        };
        var plan = _app.Get<IPrinterService>().CreatePlan(imported.Value!.ToDocument([content]), printer, PrintOptions.Default);
        Assert.Empty(plan.Issues);
        Assert.True(plan.CanPrint);
    }

    private static string GetExamplesFolder()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "LabelStudio.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return Path.Combine(folder.FullName, "docs", "exemplos");
    }
}
