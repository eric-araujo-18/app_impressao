using System.Windows.Media;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Application.UseCases;
using LabelStudio.Domain.Enums;
using LabelStudio.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace StockManager.Desktop.ViewModels;

/// <summary>Telas, abertura e atalhos do StockManager, e as cópias de segurança automáticas.</summary>
public sealed class ShellViewModel(
    IServiceProvider services,
    ShellContext context,
    ISettingsService settings,
    StoreStartupUseCase startup,
    IBackupService backups,
    TimeProvider clock,
    ErrorReporter errors)
    : ShellViewModelBase(context)
{
    /// <summary>A cópia automática espera o aplicativo abrir por completo, para não disputar o disco com a primeira tela.</summary>
    public static readonly TimeSpan AutomaticBackupDelay = TimeSpan.FromMinutes(1);

    private DateTimeOffset? _readyAt;
    private bool _isBackingUp;

    public override string AppName => SingleInstance.StockManager;

    public override ImageSource AppIcon { get; } = LoadIcon("StockManager", "StockManager.ico");

    /// <summary>
    /// Módulos da barra do alto, na ordem do sistema que a loja usava: cada um abre a sua tela, e os que reúnem mais de uma mostram abas.
    /// Alt e o número abrem o módulo; Ajustes, o último, fica sem atalho.
    /// </summary>
    public override IReadOnlyList<NavigationModule> Modules { get; } =
    [
        new("Início", "\uE80F", 1, [new(StorePage.Home, "Resumo do dia", "\uE80F", null)]),
        new("Produtos", "\uE7B8", 2,
        [
            new(StorePage.Products, "Produtos", "\uE7B8", null),
            new(StorePage.Categories, "Categorias", "\uE8FD", null),
        ]),
        new("Vendas", "\uE7BF", 3,
        [
            new(StorePage.Checkout, "Nova venda", "\uE7BF", null, AccessRight.RegisterSales),
            new(StorePage.Sales, "Vendas realizadas", "\uE81C", null),
        ]),
        new("Clientes", "\uE716", 4, [new(StorePage.Customers, "Clientes", "\uE716", null)]),
        new("Fornecedores", "\uE821", 5, [new(StorePage.Suppliers, "Fornecedores", "\uE821", null)]),
        new("A Receber", "\uE787", 6, [new(StorePage.Receivables, "Contas a receber", "\uE787", null)]),
        new("A Pagar", "\uE825", 7, [new(StorePage.Payables, "Contas a pagar", "\uE825", null, AccessRight.ManagePayables)]),
        new("Consultas", "\uE9D9", 8,
        [
            new(StorePage.Stock, "Estoque atual", "\uF156", null),
            new(StorePage.Movements, "Entradas e saídas", "\uE81C", null),
            new(StorePage.Reports, "Relatórios", "\uE9D9", null, AccessRight.ViewReports),
        ]),
        new("Caixa", "\uE8EF", 9, [new(StorePage.Cash, "Caixa", "\uE8EF", null, AccessRight.OperateCashRegister)]),
        new("Etiquetas", "\uE8EC", 0, [new(StorePage.Labels, "Etiquetas", "\uE8EC", null)]),
        new("Ajustes", "\uE713", null,
        [
            new(StorePage.Settings, "Configurações", "\uE713", null, AccessRight.ManageSettings),
            new(StorePage.Users, "Usuários", "\uE716", null, AccessRight.ManageUsers),
            new(StorePage.Backups, "Cópias de segurança", "\uE777", null, AccessRight.MakeBackups),
            new(StorePage.Exchange, "Importar e exportar", "\uE8AB", null, AccessRight.ExchangeData),
        ]),
    ];

    /// <summary>Todas as telas, na ordem dos módulos: a primeira é a inicial.</summary>
    public override IReadOnlyList<NavigationItem> Items => field ??= [.. Modules.SelectMany(module => module.Pages)];

    protected override Task<DatabaseStartupResult> OpenDataAsync() => startup.ExecuteAsync();

    protected override PageViewModel CreatePage(Enum page) => page switch
    {
        StorePage.Home => services.GetRequiredService<HomeViewModel>(),
        StorePage.Products => services.GetRequiredService<ProductsViewModel>(),
        StorePage.Categories => services.GetRequiredService<CategoriesViewModel>(),
        StorePage.Stock => services.GetRequiredService<StockViewModel>(),
        StorePage.Movements => services.GetRequiredService<MovementsViewModel>(),
        StorePage.Sales => services.GetRequiredService<SalesViewModel>(),
        StorePage.Customers => services.GetRequiredService<CustomersViewModel>(),
        StorePage.Reports => services.GetRequiredService<ReportsViewModel>(),
        StorePage.Exchange => services.GetRequiredService<ExchangeViewModel>(),
        StorePage.Backups => services.GetRequiredService<BackupsViewModel>(),
        StorePage.Settings => services.GetRequiredService<SettingsViewModel>(),
        StorePage.Users => services.GetRequiredService<UsersViewModel>(),
        StorePage.Checkout => services.GetRequiredService<CheckoutViewModel>(),
        StorePage.Labels => services.GetRequiredService<LabelsViewModel>(),
        StorePage.Receivables => services.GetRequiredService<ReceivablesViewModel>(),
        StorePage.Cash => services.GetRequiredService<CashViewModel>(),
        StorePage.Suppliers => services.GetRequiredService<SuppliersViewModel>(),
        StorePage.Payables => services.GetRequiredService<PayablesViewModel>(),
        _ => throw new ArgumentOutOfRangeException(nameof(page), page, "Tela desconhecida."),
    };

    protected override IReadOnlyList<ShortcutGroup> GetShortcuts() => StoreShortcuts.Groups;

    /// <summary>A loja controla quem usa o StockManager: ele só abre depois de alguém entrar.</summary>
    protected override bool RequiresSignIn => true;

    protected override bool CanOpen(Enum page) => page switch
    {
        // As categorias são opcionais: a loja liga em Configurações quando quer organizar os produtos por elas.
        StorePage.Categories => settings.Current.Store.UsesCategories && base.CanOpen(page),
        _ => base.CanOpen(page),
    };

    protected override void OpenUsers() => NavigateCommand.Execute(StorePage.Users);

    protected override void AnnounceReady() => _readyAt = clock.GetUtcNow();

    /// <summary>Faz a cópia automática quando ela está na hora. O serviço decide a hora; aqui só se evita começar duas vezes.</summary>
    protected override void OnTick()
    {
        if (Stage == StartupStage.Ready && !_isBackingUp && _readyAt is { } readyAt && clock.GetUtcNow() - readyAt >= AutomaticBackupDelay)
        {
            _ = RunAutomaticBackupAsync();
        }
    }

    private async Task RunAutomaticBackupAsync()
    {
        _isBackingUp = true;
        try
        {
            // A cópia lê o banco inteiro: fora da linha da interface, a janela continua respondendo.
            var result = await Task.Run(() => backups.RunAutomaticAsync());
            if (result is { Succeeded: false })
            {
                var canOpen = CanOpen(StorePage.Backups);
                Notifications.ShowError(
                    $"A cópia de segurança automática falhou. {result.ErrorMessage}",
                    canOpen ? "Ver as cópias" : null,
                    canOpen ? () => NavigateCommand.Execute(StorePage.Backups) : null);
            }
        }
        catch (Exception exception)
        {
            errors.Report(exception, "Falha na cópia de segurança automática.");
        }
        finally
        {
            _isBackingUp = false;
        }
    }
}
