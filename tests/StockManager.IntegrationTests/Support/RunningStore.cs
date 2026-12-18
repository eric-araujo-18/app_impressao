using System.Windows.Documents;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;
using StockManager.Desktop;
using StockManager.Desktop.Services;
using StockManager.Desktop.ViewModels;

namespace StockManager.IntegrationTests.Support;

/// <summary>O StockManager aberto. Use somente na linha da interface.</summary>
internal sealed class RunningStore : RunningWindow
{
    public const string AdminPassword = "balcao-2026";

    public const string EmployeePassword = "caixa-2026";

    private RunningStore(ServiceProvider services, VirtualDesk desk, DataLocation location, FixedClock clock)
        : base(services, services.GetRequiredService<ShellViewModel>())
    {
        Desk = desk;
        Location = location;
        Clock = clock;
    }

    public VirtualDesk Desk { get; }

    public DataLocation Location { get; }

    /// <summary>Relógio do aplicativo, que só anda quando o teste manda.</summary>
    public FixedClock Clock { get; }

    /// <summary>Tela de entrada aberta.</summary>
    public SignInViewModel Gate => Shell.Gate ?? throw new InvalidOperationException("A tela de entrada não está aberta.");

    public static async Task<RunningStore> StartAsync(string directory)
    {
        var desk = new VirtualDesk();
        var clock = new FixedClock();
        var location = new DataLocation(directory);
        var services = StoreServices.Create(location, collection =>
        {
            desk.Install(collection);
            collection.AddSingleton<TimeProvider>(clock);
        });
        var app = new RunningStore(services, desk, location, clock);
        await app.OpenAsync();

        // Alguns testes adiantam o relógio, e o temporizador da janela faria uma cópia automática no meio deles: só o teste delas as liga.
        await app.Get<ISettingsService>().UpdateAsync(settings => settings with { Store = settings.Store with { BackupFrequency = BackupFrequency.Off } });
        return app;
    }

    /// <summary>Cria o administrador na primeira abertura e entra.</summary>
    /// <returns>O código de recuperação mostrado.</returns>
    public async Task<string> CreateAdministratorAsync()
    {
        await WaitForAsync(() => Shell.Gate is not null, "mostrar a entrada");
        var gate = Gate;
        Assert.Equal(SignInMode.CreateAdministrator, gate.Mode);
        (gate.Name, gate.Login, gate.Password, gate.Confirmation) = ("Carla", "carla", AdminPassword, AdminPassword);
        gate.SubmitCommand.Execute(null);
        await WaitForAsync(() => gate.Mode == SignInMode.ShowCode || gate.Error.Length > 0, "criar o administrador");
        Assert.Empty(gate.Error);
        var code = gate.NewCode;
        gate.SubmitCommand.Execute(null);
        await ReadyAsync();
        return code;
    }

    /// <summary>Entra pela tela de entrada, que precisa estar aberta ou prestes a abrir.</summary>
    public async Task SignInAsync(string login, string password)
    {
        await WaitForAsync(() => Shell.Gate is not null, "mostrar a entrada");
        var gate = Gate;
        (gate.Login, gate.Password) = (login, password);
        gate.SubmitCommand.Execute(null);
        await WaitForAsync(() => Shell.Gate is null || (gate.Error.Length > 0 && !gate.SubmitCommand.IsRunning), "entrar");
        Assert.True(Shell.Gate is null, gate.Error);
        await ReadyAsync();
    }

    /// <summary>Espera a tela de um tipo ficar à vista, como depois de um botão que leva a ela.</summary>
    public async Task<T> PageAsync<T>()
        where T : PageViewModel
    {
        await WaitForAsync(() => Shell.CurrentPage is T, $"mostrar {typeof(T).Name}");
        return (T)Shell.CurrentPage!;
    }

    /// <summary>Espera a entrada sumir e a primeira tela aparecer.</summary>
    public Task ReadyAsync() =>
        WaitForAsync(() => Shell.Gate is null && Shell.Stage == StartupStage.Ready && Shell.CurrentPage is not null, "abrir a primeira tela");

    /// <summary>Grava um produto pelo mesmo serviço que as telas usam.</summary>
    /// <param name="family">Produto.</param>
    /// <param name="stock">Saldo inicial de cada variação.</param>
    public async Task<ProductFamily> AddAsync(ProductFamily family, decimal stock = 0)
    {
        var opening = family.Variations.ToDictionary(variation => variation.PublicId, _ => stock);
        var result = await Get<ICatalogService>().SaveAsync(family, opening);
        Assert.True(result.Succeeded, result.ErrorMessage);
        await IdleAsync();
        return result.Value!;
    }
}

/// <summary>
/// O que fica fora do StockManager: as janelas de arquivo e de impressão do Windows e o LabelStudio, que aqui não é aberto de verdade. Nada
/// chega a uma impressora: os relatórios impressos ficam em <see cref="Printed"/>.
/// </summary>
internal sealed class VirtualDesk : IFilePicker, ICompanionApp, IDocumentPrinter
{
    /// <summary>Resposta da próxima janela de abrir ou salvar; nulo equivale a cancelar.</summary>
    public string? NextPath { get; set; }

    /// <summary>Quantas vezes o LabelStudio foi chamado.</summary>
    public int Calls { get; private set; }

    public string Name => SingleInstance.LabelStudio;

    public bool IsInstalled { get; set; } = true;

    public bool IsOpen { get; set; }

    /// <summary>Documentos que teriam ido para a impressora.</summary>
    public List<(FlowDocument Document, string Description)> Printed { get; } = [];

    /// <summary>Falso equivale a desistir na janela de impressão.</summary>
    public bool ConfirmsPrinting { get; set; } = true;

    public void Install(IServiceCollection services)
    {
        services.AddSingleton<IFilePicker>(this);
        services.AddSingleton<ICompanionApp>(this);
        services.AddSingleton<IDocumentPrinter>(this);
    }

    public bool Open()
    {
        Calls++;
        return IsInstalled;
    }

    public string? PickFileToOpen(string title, params FileFilter[] filters) => NextPath;

    public string? PickFileToSave(string title, string suggestedName, FileFilter filter, string? directory = null) =>
        NextPath is null ? null : Path.ChangeExtension(NextPath, filter.Extension);

    public string? PickFolder(string title, string? initialDirectory = null) => NextPath;

    public bool Print(FlowDocument document, string description)
    {
        if (ConfirmsPrinting)
        {
            Printed.Add((document, description));
        }

        return ConfirmsPrinting;
    }
}

/// <summary>Produtos usados nos testes de interface.</summary>
internal static class SampleStore
{
    /// <summary>Camiseta em dois tamanhos e duas cores.</summary>
    public static ProductFamily Shirt => new()
    {
        Name = "Camiseta básica",
        Brand = "Algodão Bom",
        Price = 59.90m,
        Cost = 24.50m,
        MinimumStock = 3,
        Variations =
        [
            new() { Size = "P", Color = "Preta" },
            new() { Size = "P", Color = "Branca" },
            new() { Size = "M", Color = "Preta" },
            new() { Size = "M", Color = "Branca" },
        ],
    };

    /// <summary>Produto sem tamanhos nem cores.</summary>
    public static ProductFamily Belt => new() { Name = "Cinto de couro", Price = 129m, Cost = 61m, Variations = [new()] };
}
