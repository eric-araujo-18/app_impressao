using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Infrastructure.Logging;
using LabelStudio.Infrastructure.Persistence;
using LabelStudio.Infrastructure.Printers;
using LabelStudio.Infrastructure.Printers.Elgin;
using LabelStudio.Infrastructure.Printers.Epl;
using LabelStudio.Infrastructure.Printers.Ppla;
using LabelStudio.Infrastructure.Printers.Transports;
using LabelStudio.Infrastructure.Printers.Windows;
using LabelStudio.Infrastructure.Printers.Zpl;
using LabelStudio.Infrastructure.Repositories;
using LabelStudio.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LabelStudio.Infrastructure;

/// <summary>Registro de persistência, impressão, armazenamento e logs.</summary>
public static class DependencyInjection
{
    /// <param name="services">Coleção de serviços.</param>
    /// <param name="location">Pasta de dados a usar.</param>
    /// <param name="application">Aplicativo em execução: um dos nomes de <see cref="SingleInstance"/>.</param>
    public static IServiceCollection AddLabelStudioInfrastructure(
        this IServiceCollection services,
        IDataLocation location,
        string application = SingleInstance.LabelStudio)
    {
        services.AddSingleton(location);
        services.AddSingleton(new AppIdentity(application));
        services.AddSingleton(new CurrentUser(Environment.UserName));
        services.AddSingleton<ICompanionApp, CompanionApp>();
        services.AddSingleton<DataFolderLock>();
        services.AddSingleton<IDraftStore, FileDraftStore>();
        services.AddSingleton<ILoggerProvider, FileLoggerProvider>();
        services.AddLogging(logging => logging
            .SetMinimumLevel(LogLevel.Information)
            .AddFilter("Microsoft", LogLevel.Warning));
        return services.AddPersistence(location).AddPrinting();
    }

    private static IServiceCollection AddPersistence(this IServiceCollection services, IDataLocation location)
    {
        services.AddDbContextFactory<LabelStudioDbContext>(options => DatabaseOptions.Configure(options, location.DatabaseFile));
        services.AddSingleton<IDatabaseInitializer, DatabaseInitializer>();
        services.AddSingleton<IDatabaseMaintenance, DatabaseMaintenance>();
        services.AddSingleton<IDataChangeMonitor, DataChangeMonitor>();
        services.AddSingleton<ICatalogRepository, CatalogRepository>();
        services.AddSingleton<ICategoryRepository, CategoryRepository>();
        services.AddSingleton<IStockRepository, StockRepository>();
        services.AddSingleton<ICustomerRepository, CustomerRepository>();
        services.AddSingleton<ISaleRepository, SaleRepository>();
        services.AddSingleton<ICashRepository, CashRepository>();
        services.AddSingleton<ISupplierRepository, SupplierRepository>();
        services.AddSingleton<IPayableRepository, PayableRepository>();
        services.AddSingleton<IPictureRepository, PictureRepository>();
        services.AddSingleton<IImportRepository, ImportRepository>();
        services.AddSingleton<IBackupRepository, BackupRepository>();
        services.AddSingleton<IUserRepository, UserRepository>();
        services.AddSingleton<ILabelRequestRepository, LabelRequestRepository>();
        services.AddSingleton<ILabelTemplateRepository, LabelTemplateRepository>();
        services.AddSingleton<IPrinterConfigurationRepository, PrinterConfigurationRepository>();
        services.AddSingleton<IPrintHistoryRepository, PrintHistoryRepository>();
        services.AddSingleton<IApplicationSettingRepository, ApplicationSettingRepository>();
        return services;
    }

    private static IServiceCollection AddPrinting(this IServiceCollection services)
    {
        // Para suportar outro modelo, basta registrar mais uma implementação de IPrinterModel aqui.
        services.AddSingleton<IPrinterModel, ElginL42ProFull>();
        services.AddSingleton<IPrinterModelCatalog, PrinterModelCatalog>();

        services.AddSingleton<INativeLabelGenerator, ZplLabelGenerator>();
        services.AddSingleton<INativeLabelGenerator, PplaLabelGenerator>();
        services.AddSingleton<INativeLabelGenerator>(provider => CreateEplGenerator(provider, EplDialect.Epl2));
        services.AddSingleton<INativeLabelGenerator>(provider => CreateEplGenerator(provider, EplDialect.Pplb));

        services.AddSingleton<IPrintTransport, WindowsQueueTransport>();
        services.AddSingleton<IPrintTransport, TcpTransport>();
        services.AddSingleton<IPrintTransport, SerialTransport>();
        services.AddSingleton<IPrintSimulator, PrintSimulator>();
        services.AddSingleton<IWindowsDriverPrinter, WindowsDriverPrinter>();
        services.AddSingleton<IPrinterDiscovery, PrinterDiscovery>();
        return services;
    }

    private static EplLabelGenerator CreateEplGenerator(IServiceProvider provider, EplDialect dialect) =>
        ActivatorUtilities.CreateInstance<EplLabelGenerator>(provider, dialect);
}
