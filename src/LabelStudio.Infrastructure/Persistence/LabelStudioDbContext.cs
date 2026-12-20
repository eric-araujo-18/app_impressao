using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace LabelStudio.Infrastructure.Persistence;

/// <summary>Banco de dados local (SQLite), compartilhado pelo LabelStudio e pelo StockManager.</summary>
public sealed class LabelStudioDbContext(DbContextOptions<LabelStudioDbContext> options) : DbContext(options)
{
    /// <summary>Coluna auxiliar com o texto pesquisável sem acentos e em maiúsculas.</summary>
    internal const string SearchTextColumn = "SearchText";

    public DbSet<Product> Products => Set<Product>();

    public DbSet<ProductFamily> ProductFamilies => Set<ProductFamily>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Sale> Sales => Set<Sale>();

    public DbSet<SaleItem> SaleItems => Set<SaleItem>();

    public DbSet<SalePayment> SalePayments => Set<SalePayment>();

    public DbSet<PaymentReceipt> PaymentReceipts => Set<PaymentReceipt>();

    public DbSet<CashSession> CashSessions => Set<CashSession>();

    public DbSet<CashEntry> CashEntries => Set<CashEntry>();

    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<Payable> Payables => Set<Payable>();

    public DbSet<PayablePayment> PayablePayments => Set<PayablePayment>();

    public DbSet<Picture> Pictures => Set<Picture>();

    public DbSet<BackupRecord> BackupRecords => Set<BackupRecord>();

    public DbSet<LabelRequest> LabelRequests => Set<LabelRequest>();

    public DbSet<LabelTemplate> LabelTemplates => Set<LabelTemplate>();

    public DbSet<LabelElement> LabelElements => Set<LabelElement>();

    public DbSet<PrinterConfiguration> PrinterConfigurations => Set<PrinterConfiguration>();

    public DbSet<PrintHistoryEntry> PrintHistory => Set<PrintHistoryEntry>();

    public DbSet<ApplicationSetting> ApplicationSettings => Set<ApplicationSetting>();

    public DbSet<UserAccount> UserAccounts => Set<UserAccount>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LabelStudioDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    /// <summary>O SQLite não guarda o tipo de horário; todas as datas do banco são UTC.</summary>
    private sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        value => value,
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
