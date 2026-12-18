using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabelStudio.Infrastructure.Persistence.Configurations;

internal sealed class PictureTable : IEntityTypeConfiguration<Picture>
{
    public void Configure(EntityTypeBuilder<Picture> builder) => builder.ToTable("Pictures");
}

internal sealed class NumberSequenceTable : IEntityTypeConfiguration<NumberSequence>
{
    public void Configure(EntityTypeBuilder<NumberSequence> builder)
    {
        builder.ToTable("NumberSequences");
        builder.HasKey(sequence => sequence.Name);
    }
}

internal sealed class BackupRecordTable : IEntityTypeConfiguration<BackupRecord>
{
    public void Configure(EntityTypeBuilder<BackupRecord> builder)
    {
        builder.ToTable("BackupRecords");
        builder.HasIndex(record => record.CreatedAtUtc);
    }
}

internal sealed class LabelRequestTable : IEntityTypeConfiguration<LabelRequest>
{
    public void Configure(EntityTypeBuilder<LabelRequest> builder)
    {
        builder.ToTable("LabelRequests");
        builder.HasMany(request => request.Items)
            .WithOne()
            .HasForeignKey(item => item.LabelRequestId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <remarks>
/// As colunas que chegaram depois da tabela, em versões novas, têm valor padrão: o SQLite só acrescenta uma coluna obrigatória com ele.
/// </remarks>
internal sealed class LabelRequestItemTable : IEntityTypeConfiguration<LabelRequestItem>
{
    public void Configure(EntityTypeBuilder<LabelRequestItem> builder)
    {
        builder.ToTable("LabelRequestItems");
        builder.Property(item => item.HidesPrice).HasDefaultValue(false);
        builder.Property(item => item.HidesWholesalePrice).HasDefaultValue(false);
    }
}
