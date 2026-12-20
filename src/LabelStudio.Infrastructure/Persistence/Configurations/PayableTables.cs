using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabelStudio.Infrastructure.Persistence.Configurations;

/// <remarks>Criados na migração: gatilhos que recusam apagar contas e pagamentos.</remarks>
internal sealed class PayableTable : IEntityTypeConfiguration<Payable>
{
    public void Configure(EntityTypeBuilder<Payable> builder)
    {
        builder.ToTable("Payables");
        builder.Property(payable => payable.Amount).HasCents();
        builder.Property(payable => payable.Paid).HasCents();
        builder.Property(payable => payable.Description).HasMaxLength(Payable.DescriptionMaxLength);
        builder.Property(payable => payable.Document).HasMaxLength(Payable.DocumentMaxLength);
        builder.Property(payable => payable.Notes).HasMaxLength(Payable.NotesMaxLength);
        builder.Property(payable => payable.RegisteredBy).HasMaxLength(Sale.PersonMaxLength);
        builder.Property(payable => payable.CancelledBy).HasMaxLength(Sale.PersonMaxLength);
        builder.Property(payable => payable.CancellationReason).HasMaxLength(Payable.ReasonMaxLength);
        builder.HasIndex(payable => payable.DueOn);
        builder.HasIndex(payable => payable.GroupId);
        builder.HasOne(payable => payable.Supplier)
            .WithMany()
            .HasForeignKey(payable => payable.SupplierId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(payable => payable.Payments)
            .WithOne()
            .HasForeignKey(payment => payment.PayableId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PayablePaymentTable : IEntityTypeConfiguration<PayablePayment>
{
    public void Configure(EntityTypeBuilder<PayablePayment> builder)
    {
        builder.ToTable("PayablePayments");
        builder.Property(payment => payment.Amount).HasCents();
        builder.Property(payment => payment.Notes).HasMaxLength(PayablePayment.NotesMaxLength);
        builder.Property(payment => payment.RegisteredBy).HasMaxLength(Sale.PersonMaxLength);
        builder.Property(payment => payment.ReversedBy).HasMaxLength(Sale.PersonMaxLength);
        builder.Property(payment => payment.ReversalReason).HasMaxLength(Payable.ReasonMaxLength);
        builder.HasIndex(payment => payment.BatchId);
        builder.HasIndex(payment => payment.PaidOn);
        builder.HasOne<CashEntry>()
            .WithMany()
            .HasForeignKey(payment => payment.CashEntryId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
