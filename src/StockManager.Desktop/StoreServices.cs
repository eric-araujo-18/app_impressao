using LabelStudio.Application;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Infrastructure;
using LabelStudio.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;
using StockManager.Desktop.Services;
using StockManager.Desktop.ViewModels;

namespace StockManager.Desktop;

/// <summary>Composição do aplicativo: as regras e os dados comuns da solução mais os serviços e as telas do StockManager.</summary>
public static class StoreServices
{
    /// <param name="location">Pasta de dados, a mesma do LabelStudio.</param>
    /// <param name="replace">Troca serviços antes da montagem; usado pelos testes no lugar de janelas do Windows e do LabelStudio.</param>
    public static ServiceProvider Create(IDataLocation location, Action<IServiceCollection>? replace = null)
    {
        var services = new ServiceCollection()
            .AddLabelStudioApplication()
            .AddLabelStudioInfrastructure(location, SingleInstance.StockManager)
            .AddUserInterface();
        replace?.Invoke(services);
        return services.BuildServiceProvider();
    }

    private static IServiceCollection AddUserInterface(this IServiceCollection services)
    {
        services.AddPresentation();

        // Branco, cinza e um único azul: as cores do StockManager por cima das do tema comum.
        services.AddSingleton(new ThemePalette("/StockManager;component/Resources/Palette"));
        services.AddSingleton<PageServices>();
        services.AddSingleton<CatalogCoordinator>();
        services.AddSingleton<SalesCoordinator>();
        services.AddSingleton<ReceiptPrinter>();
        services.AddSingleton<FinancePrinter>();
        services.AddSingleton<FinanceCoordinator>();
        services.AddSingleton<SheetExporter>();
        services.AddSingleton<IDocumentPrinter, DocumentPrinter>();

        // As telas são únicas: voltar a uma delas mantém o que o usuário estava fazendo.
        services.AddSingleton<ShellViewModel>();
        services.AddSingleton<HomeViewModel>();
        services.AddSingleton<ProductsViewModel>();
        services.AddSingleton<CategoriesViewModel>();
        services.AddSingleton<StockViewModel>();
        services.AddSingleton<MovementsViewModel>();
        services.AddSingleton<SalesViewModel>();
        services.AddSingleton<CustomersViewModel>();
        services.AddSingleton<ReportsViewModel>();
        services.AddSingleton<ExchangeViewModel>();
        services.AddSingleton<BackupsViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<UsersViewModel>();
        services.AddSingleton<CheckoutViewModel>();
        services.AddSingleton<LabelsViewModel>();
        services.AddSingleton<ReceivablesViewModel>();
        services.AddSingleton<CashViewModel>();
        services.AddSingleton<SuppliersViewModel>();
        services.AddSingleton<PayablesViewModel>();
        return services;
    }
}
