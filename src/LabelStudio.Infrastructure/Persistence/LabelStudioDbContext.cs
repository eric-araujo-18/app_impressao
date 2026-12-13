using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace LabelStudio.Infrastructure.Persistence;

/// <summary>Banco de dados local do LabelStudio (SQLite).</summary>
public sealed class LabelStudioDbContext(DbContextOptions<LabelStudioDbContext> options) : DbContext(options)
{
    /// <summary>Coluna auxiliar com o texto pesquisável sem acentos e em maiúsculas.</summary>
    internal const string SearchTextColumn = "SearchText";

    public DbSet<Product> Products => Set<Product>();

    public DbSet<LabelTemplate> LabelTemplates => Set<LabelTemplate>();

    public DbSet<LabelElement> LabelElements => Set<LabelElement>();

    public DbSet<PrinterConfiguration> PrinterConfigurations => Set<PrinterConfiguration>();

    public DbSet<PrintHistoryEntry> PrintHistory => Set<PrintHistoryEntry>();

    public DbSet<ApplicationSetting> ApplicationSettings => Set<ApplicationSetting>();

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
