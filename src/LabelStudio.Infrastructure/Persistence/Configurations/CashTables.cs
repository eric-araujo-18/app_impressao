using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabelStudio.Infrastructure.Persistence.Configurations;

/// <remarks>Criados na migração: gatilhos que recusam apagar caixas e lançamentos.</remarks>
internal sealed class CashSessionTable : IEntityTypeConfiguration<CashSession>
{
    /// <summary>Coluna calculada pelo banco que vale 1 enquanto o caixa está aberto e fica vazia depois de fechado.</summary>
    internal const string OpenMarker = "OpenMarker";

    public void Configure(EntityTypeBuilder<CashSession> builder)
    {
        builder.ToTable("CashSessions");
        builder.HasIndex(session => session.Number).IsUnique();

        // O índice único sobre a marca impede dois caixas abertos ao mesmo tempo, mesmo com dois computadores abrindo juntos; os
        // fechados ficam com a marca vazia e não contam.
        builder.Property<int?>(OpenMarker).HasComputedColumnSql("CASE WHEN \"ClosedAtUtc\" IS NULL THEN 1 END", stored: true);
        builder.HasIndex(OpenMarker).IsUnique().HasDatabaseName("IX_CashSessions_Open");
        builder.HasIndex(session => session.OpenedAtUtc);
        builder.Property(session => session.OpenedBy).HasMaxLength(Sale.PersonMaxLength);
        builder.Property(session => session.ClosedBy).HasMaxLength(Sale.PersonMaxLength);
        builder.Property(session => session.OpeningSource).HasMaxLength(CashSession.SourceMaxLength);
        builder.Property(session => session.OpeningNotes).HasMaxLength(CashSession.NotesMaxLength);
        builder.Property(session => session.ClosingNotes).HasMaxLength(CashSession.NotesMaxLength);
        builder.Property(session => session.OpeningAmount).HasCents();
        builder.Property(session => session.ExpectedAmount).HasCents();
        builder.Property(session => session.CountedAmount).HasCents();
        builder.Property(session => session.LeftInDrawer).HasCents();
        builder.Ignore(session => session.Difference);
        builder.HasMany(session => session.Entries)
            .WithOne()
            .HasForeignKey(entry => entry.CashSessionId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class CashEntryTable : IEntityTypeConfiguration<CashEntry>
{
    public void Configure(EntityTypeBuilder<CashEntry> builder)
    {
        builder.ToTable("CashEntries");
        builder.HasIndex(entry => entry.OccurredAtUtc);
        builder.Property(entry => entry.Amount).HasCents();
        builder.Property(entry => entry.Description).HasMaxLength(CashEntry.DescriptionMaxLength);
        builder.Property(entry => entry.RegisteredBy).HasMaxLength(Sale.PersonMaxLength);
    }
}
