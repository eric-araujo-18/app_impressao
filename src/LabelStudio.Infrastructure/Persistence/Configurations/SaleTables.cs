using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabelStudio.Infrastructure.Persistence.Configurations;

/// <remarks>Um gatilho, criado na migração, recusa apagar vendas. Uma migração que recrie esta tabela precisa recriá-lo.</remarks>
internal sealed class SaleTable : IEntityTypeConfiguration<Sale>
{
    public void Configure(EntityTypeBuilder<Sale> builder)
    {
        builder.ToTable("Sales");

        // Gravar de novo a mesma venda, por um clique repetido, esbarra neste índice em vez de criar outra.
        builder.HasIndex(sale => sale.PublicId).IsUnique();
        builder.HasIndex(sale => sale.Number).IsUnique();
        builder.HasIndex(sale => sale.SoldAtUtc);
        builder.Property(sale => sale.CustomerName).HasMaxLength(Customer.NameMaxLength);
        builder.Property(sale => sale.Notes).HasMaxLength(Sale.NotesMaxLength);
        builder.Property(sale => sale.CancellationReason).HasMaxLength(Sale.ReasonMaxLength);
        builder.Property(sale => sale.Subtotal).HasCents();
        builder.Property(sale => sale.PromotionDiscount).HasCents();
        builder.Property(sale => sale.ItemDiscount).HasCents();
        builder.Property(sale => sale.SaleDiscount).HasCents();
        builder.Property(sale => sale.Total).HasCents();
        builder.Property(sale => sale.ReturnedTotal).HasCents();
        builder.Property(sale => sale.RefundedTotal).HasCents();
        builder.HasOne(sale => sale.Customer)
            .WithMany()
            .HasForeignKey(sale => sale.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(sale => sale.Items).WithOne().HasForeignKey(item => item.SaleId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(sale => sale.Payments).WithOne().HasForeignKey(payment => payment.SaleId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(sale => sale.Returns).WithOne().HasForeignKey(item => item.SaleId).OnDelete(DeleteBehavior.Cascade);
        builder.Property<string>(LabelStudioDbContext.SearchTextColumn).IsRequired();
    }
}

internal sealed class SaleItemTable : IEntityTypeConfiguration<SaleItem>
{
    public void Configure(EntityTypeBuilder<SaleItem> builder)
    {
        builder.ToTable("SaleItems");
        builder.Property(item => item.ProductName).HasMaxLength(Product.NameMaxLength);
        builder.Property(item => item.ProductCode).HasMaxLength(Product.CodeMaxLength);
        builder.Property(item => item.Quantity).HasThousandths();
        builder.Property(item => item.ReturnedQuantity).HasThousandths();
        builder.Property(item => item.ListPrice).HasCents();
        builder.Property(item => item.UnitPrice).HasCents();
        builder.Property(item => item.UnitCost).HasCents();
        builder.Property(item => item.Discount).HasCents();
        builder.Property(item => item.SaleDiscountShare).HasCents();
        builder.Property(item => item.Total).HasCents();
        builder.Property(item => item.ReturnedAmount).HasCents();
        builder.Property(item => item.IsWholesale).HasDefaultValue(false);
        builder.HasOne(item => item.Product)
            .WithMany()
            .HasForeignKey(item => item.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SalePaymentTable : IEntityTypeConfiguration<SalePayment>
{
    public void Configure(EntityTypeBuilder<SalePayment> builder)
    {
        builder.ToTable("SalePayments");
        builder.Property(payment => payment.Reference).HasMaxLength(SalePayment.ReferenceMaxLength);
        builder.Property(payment => payment.Notes).HasMaxLength(SalePayment.NotesMaxLength);
        builder.Property(payment => payment.Amount).HasCents();
        builder.Property(payment => payment.ReceivedAmount).HasCents();
        builder.HasIndex(payment => payment.DueDate);
        builder.HasMany(payment => payment.Receipts)
            .WithOne()
            .HasForeignKey(receipt => receipt.SalePaymentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

/// <remarks>Um gatilho, criado na migração, recusa apagar recebimentos: um engano é estornado, nunca apagado.</remarks>
internal sealed class PaymentReceiptTable : IEntityTypeConfiguration<PaymentReceipt>
{
    public void Configure(EntityTypeBuilder<PaymentReceipt> builder)
    {
        builder.ToTable("PaymentReceipts");
        builder.HasIndex(receipt => receipt.BatchId);
        builder.HasIndex(receipt => receipt.RegisteredAtUtc);
        builder.Property(receipt => receipt.Amount).HasCents();
        builder.Property(receipt => receipt.Notes).HasMaxLength(PaymentReceipt.NotesMaxLength);
        builder.Property(receipt => receipt.RegisteredBy).HasMaxLength(Sale.PersonMaxLength);
        builder.Property(receipt => receipt.ReversedBy).HasMaxLength(Sale.PersonMaxLength);
        builder.Property(receipt => receipt.ReversalReason).HasMaxLength(Sale.ReasonMaxLength);
        builder.HasOne<Sale>().WithMany().HasForeignKey(receipt => receipt.SaleId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SaleReturnTable : IEntityTypeConfiguration<SaleReturn>
{
    public void Configure(EntityTypeBuilder<SaleReturn> builder)
    {
        builder.ToTable("SaleReturns");
        builder.HasIndex(saleReturn => saleReturn.PublicId).IsUnique();
        builder.HasIndex(saleReturn => saleReturn.ReturnedAtUtc);
        builder.Property(saleReturn => saleReturn.Reason).HasMaxLength(Sale.ReasonMaxLength);
        builder.Property(saleReturn => saleReturn.Amount).HasCents();
        builder.Property(saleReturn => saleReturn.RefundAmount).HasCents();
        builder.HasMany(saleReturn => saleReturn.Items)
            .WithOne()
            .HasForeignKey(item => item.SaleReturnId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SaleReturnItemTable : IEntityTypeConfiguration<SaleReturnItem>
{
    public void Configure(EntityTypeBuilder<SaleReturnItem> builder)
    {
        builder.ToTable("SaleReturnItems");
        builder.Property(item => item.Quantity).HasThousandths();
        builder.Property(item => item.Amount).HasCents();
        builder.HasOne(item => item.SaleItem)
            .WithMany()
            .HasForeignKey(item => item.SaleItemId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
