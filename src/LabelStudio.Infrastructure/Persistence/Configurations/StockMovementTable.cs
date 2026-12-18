using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabelStudio.Infrastructure.Persistence.Configurations;

/// <remarks>
/// Dois gatilhos, criados na migração, recusam alterar e apagar linhas. Uma migração que recrie esta tabela precisa recriá-los.
/// </remarks>
internal sealed class StockMovementTable : IEntityTypeConfiguration<StockMovement>
{
    public void Configure(EntityTypeBuilder<StockMovement> builder)
    {
        builder.ToTable("StockMovements");
        builder.Property(movement => movement.Quantity).HasThousandths();
        builder.Property(movement => movement.Balance).HasThousandths();
        builder.Property(movement => movement.Reason).HasMaxLength(StockMovement.ReasonMaxLength);
        builder.Property(movement => movement.Notes).HasMaxLength(StockMovement.NotesMaxLength);
        builder.Property(movement => movement.RegisteredBy).HasMaxLength(StockMovement.UserMaxLength);
        // A coluna chegou na versão 1.1.0, numa tabela que já tinha dados: o valor padrão vale para as movimentações antigas.
        builder.Property(movement => movement.Document).HasMaxLength(StockMovement.DocumentMaxLength).HasDefaultValue(string.Empty);
        builder.HasOne(movement => movement.Product)
            .WithMany()
            .HasForeignKey(movement => movement.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(movement => movement.Sale)
            .WithMany()
            .HasForeignKey(movement => movement.SaleId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(movement => movement.OccurredAtUtc);
    }
}
