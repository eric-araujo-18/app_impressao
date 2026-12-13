using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabelStudio.Infrastructure.Persistence.Configurations;

internal sealed class ProductTable : IEntityTypeConfiguration<Product>
{
    private const int CentsPerUnit = 100;

    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Products");
        builder.Property(product => product.Name).HasMaxLength(Product.NameMaxLength);
        builder.Property(product => product.Code).HasMaxLength(Product.CodeMaxLength);
        builder.Property(product => product.Size).HasMaxLength(Product.SizeMaxLength);
        builder.Property(product => product.Color).HasMaxLength(Product.ColorMaxLength);
        builder.Property(product => product.Barcode).HasMaxLength(Product.BarcodeMaxLength);

        // Centavos inteiros: o SQLite não tem tipo decimal e valores de ponto flutuante acumulariam erros.
        builder.Property(product => product.Price)
            .HasColumnName("PriceCents")
            .HasConversion(
                price => price == null ? (long?)null : (long)decimal.Round(price.Value * CentsPerUnit),
                cents => cents == null ? null : (decimal)cents.Value / CentsPerUnit);

        builder.Property<string>(LabelStudioDbContext.SearchTextColumn).IsRequired();
        builder.HasIndex(LabelStudioDbContext.SearchTextColumn);
    }
}
