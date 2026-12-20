using LabelStudio.Application.Editing;
using LabelStudio.Application.Exchange;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Reports;
using LabelStudio.Application.Services;
using LabelStudio.Application.UseCases;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LabelStudio.Application;

/// <summary>Registro dos serviços da camada de aplicação.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddLabelStudioApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<StoreEvents>();
        services.AddSingleton<AccessControl>();
        services.AddSingleton<IUserService, UserService>();
        services.AddSingleton<IProductService, ProductService>();
        services.AddSingleton<ICatalogService, CatalogService>();
        services.AddSingleton<ICategoryService, CategoryService>();
        services.AddSingleton<IStockService, StockService>();
        services.AddSingleton<ICustomerService, CustomerService>();
        services.AddSingleton<ISaleService, SaleService>();
        services.AddSingleton<IReceivableService, ReceivableService>();
        services.AddSingleton<ICashService, CashService>();
        services.AddSingleton<ISupplierService, SupplierService>();
        services.AddSingleton<IPayableService, PayableService>();
        services.AddSingleton<IStoreSettingsService, StoreSettingsService>();
        services.AddSingleton<IImportService, ImportService>();
        services.AddSingleton<IExportService, ExportService>();
        services.AddSingleton<IBackupService, BackupService>();
        services.AddSingleton<IReportService, ReportService>();
        services.AddSingleton<ILabelRequestService, LabelRequestService>();
        services.AddSingleton<ITemplateService, TemplateService>();
        services.AddSingleton<IPrinterConfigurationService, PrinterConfigurationService>();
        services.AddSingleton<IPrintHistoryService, PrintHistoryService>();
        services.AddSingleton<IPrinterService, PrinterService>();

        // Há uma única etiqueta em edição, compartilhada por todas as telas.
        services.AddSingleton<LabelEditingSession>();

        services.AddTransient<StartupUseCase>();
        services.AddTransient<StoreStartupUseCase>();
        services.AddTransient<GetDashboardUseCase>();
        services.AddTransient<PrintTestLabelUseCase>();
        services.AddTransient<ExportLabelUseCase>();
        services.AddTransient<TemplateFileUseCase>();
        return services;
    }
}
