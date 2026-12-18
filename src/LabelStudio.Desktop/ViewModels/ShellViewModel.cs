using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Editing;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Application.UseCases;
using LabelStudio.Desktop.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace LabelStudio.Desktop.ViewModels;

/// <summary>Telas, abertura e atalhos do LabelStudio.</summary>
public sealed partial class ShellViewModel(IServiceProvider services, ShellContext context, StartupUseCase startup)
    : ShellViewModelBase(context)
{
    private PrinterConfiguration? _detectedPrinter;

    public override string AppName => SingleInstance.LabelStudio;

    public override ImageSource AppIcon { get; } = LoadIcon("LabelStudio", "LabelStudio.ico");

    public override IReadOnlyList<NavigationItem> Items { get; } =
    [
        new(AppPage.Home, "Início", "\uE80F", 1),
        new(AppPage.Editor, "Criar etiqueta", "\uE8EC", 2),
        new(AppPage.Products, "Produtos", "\uE7B8", 3),
        new(AppPage.Templates, "Modelos salvos", "\uE8F1", 4),
        new(AppPage.History, "Histórico", "\uE81C", 5),
        new(AppPage.Printers, "Impressoras", "\uE749", 6),
        new(AppPage.Settings, "Configurações", "\uE713", 7),
    ];

    protected override async Task<DatabaseStartupResult> OpenDataAsync()
    {
        var report = await startup.ExecuteAsync();
        _detectedPrinter = report.DetectedPrinter;
        return report.Database;
    }

    protected override async Task PrepareAsync()
    {
        await services.GetRequiredService<PrinterSelection>().RefreshAsync();
        await services.GetRequiredService<DraftKeeper>().LoadAsync();
    }

    /// <summary>O StockManager chama o LabelStudio já aberto quando deixa um pedido de etiquetas.</summary>
    public override Task OnCalledAsync() => ReceiveLabelsAsync();

    protected override void AnnounceReady()
    {
        if (_detectedPrinter is { } printer)
        {
            Notifications.ShowSuccess(
                $"A impressora {printer.Name} foi reconhecida e já está selecionada.",
                "Conferir",
                () => NavigateCommand.Execute(AppPage.Printers));
        }

        // Aberto pelo StockManager, o pedido já está à espera.
        _ = ReceiveLabelsAsync();
    }

    protected override bool HandleAppShortcut(Key key, ModifierKeys modifiers)
    {
        if (key != Key.N || modifiers != ModifierKeys.Control)
        {
            return false;
        }

        NewLabelCommand.Execute(null);
        return true;
    }

    protected override IReadOnlyList<ShortcutGroup> GetShortcuts() => EditorShortcuts.Groups;

    protected override PageViewModel CreatePage(Enum page) => page switch
    {
        AppPage.Home => services.GetRequiredService<HomeViewModel>(),
        AppPage.Editor => services.GetRequiredService<EditorViewModel>(),
        AppPage.Products => services.GetRequiredService<ProductsViewModel>(),
        AppPage.Templates => services.GetRequiredService<TemplatesViewModel>(),
        AppPage.History => services.GetRequiredService<HistoryViewModel>(),
        AppPage.Printers => services.GetRequiredService<PrintersViewModel>(),
        AppPage.Settings => services.GetRequiredService<SettingsViewModel>(),
        _ => throw new ArgumentOutOfRangeException(nameof(page), page, "Tela desconhecida."),
    };

    [RelayCommand]
    private async Task NewLabelAsync() => await services.GetRequiredService<EditorLoader>().NewLabelAsync();

    /// <summary>
    /// Atende o pedido de etiquetas do StockManager: a etiqueta em edição passa a ter os produtos pedidos, como estão agora no cadastro,
    /// e o usuário escolhe o modelo, confere e imprime como sempre.
    /// </summary>
    private async Task ReceiveLabelsAsync()
    {
        try
        {
            if (Stage != StartupStage.Ready)
            {
                return;
            }

            if (Dialogs.Open.Count > 0)
            {
                // A janela aberta, como a visualização da impressão, usa a etiqueta atual: o pedido espera o usuário terminar.
                Notifications.ShowInfo(
                    "O StockManager mandou etiquetas para imprimir. Termine o que está fazendo e clique em Receber.",
                    "Receber",
                    () => _ = ReceiveLabelsAsync());
                return;
            }

            var contents = await services.GetRequiredService<ILabelRequestService>().TakeAsync();
            if (contents.Count == 0)
            {
                return;
            }

            var session = services.GetRequiredService<LabelEditingSession>();
            session.ReplaceContents(contents);
            var received = session.Document;
            NavigateCommand.Execute(AppPage.Editor);
            Notifications.ShowSuccess(
                contents.Count == 1
                    ? "Chegou 1 etiqueta do StockManager. Escolha o modelo, confira e imprima."
                    : $"Chegaram {contents.Count} etiquetas do StockManager. Escolha o modelo, confira e imprima.",
                "Desfazer",
                () =>
                {
                    // Depois de outras mudanças, desfazer aqui apagaria a mudança errada; o Ctrl+Z continua disponível.
                    if (ReferenceEquals(session.Document, received))
                    {
                        session.Undo();
                    }
                });
        }
        catch (Exception exception)
        {
            services.GetRequiredService<ErrorReporter>().Report(exception, "Falha ao receber o pedido de etiquetas do StockManager.");
        }
    }
}
