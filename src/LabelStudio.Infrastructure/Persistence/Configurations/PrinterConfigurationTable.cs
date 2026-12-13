using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabelStudio.Infrastructure.Persistence.Configurations;

internal sealed class PrinterConfigurationTable : IEntityTypeConfiguration<PrinterConfiguration>
{
    public void Configure(EntityTypeBuilder<PrinterConfiguration> builder)
    {
        builder.ToTable("PrinterConfigurations");
        builder.Property(printer => printer.Name).HasMaxLength(PrinterConfiguration.NameMaxLength);
        builder.Ignore(printer => printer.IsSimulation);
    }
}
