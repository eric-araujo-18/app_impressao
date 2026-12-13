using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabelStudio.Infrastructure.Persistence.Configurations;

internal sealed class PrintHistoryTable : IEntityTypeConfiguration<PrintHistoryEntry>
{
    public void Configure(EntityTypeBuilder<PrintHistoryEntry> builder)
    {
        builder.ToTable("PrintHistory");
        builder.HasIndex(entry => entry.RequestedAtUtc);
        builder.Property<string>(LabelStudioDbContext.SearchTextColumn).IsRequired();
    }
}
