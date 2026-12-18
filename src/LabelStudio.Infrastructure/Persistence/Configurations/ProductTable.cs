using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabelStudio.Infrastructure.Persistence.Configurations;

internal sealed class ProductTable : IEntityTypeConfiguration<Product>
{
    private const string IgnoreCase = "NOCASE";

    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Products");
        builder.HasIndex(product => product.PublicId).IsUnique();
        builder.Property(product => product.Name).HasMaxLength(Product.NameMaxLength);
        builder.Property(product => product.Code).HasMaxLength(Product.CodeMaxLength).UseCollation(IgnoreCase);
        builder.Property(product => product.Size).HasMaxLength(Product.SizeMaxLength);
        builder.Property(product => product.Color).HasMaxLength(Product.ColorMaxLength);
        builder.Property(product => product.Barcode).HasMaxLength(Product.BarcodeMaxLength).UseCollation(IgnoreCase);
        builder.Property(product => product.Price).HasCents();
        builder.Property(product => product.PromotionalPrice).HasCents();
        builder.Property(product => product.Cost).HasCents();
        builder.Property(product => product.MinimumStock).HasThousandths();

        // O saldo só muda junto com uma movimentação, em StockLedger: gravar um produto nunca o altera.
        var stock = builder.Property(product => product.Stock).HasThousandths().HasDefaultValue(0m).Metadata;
        stock.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
        stock.SetAfterSaveBehavior(PropertySaveBehavior.Ignore);

        // Os vazios e os repetidos que vieram da versão 1.0.0 ficam de fora; todo o resto é exclusivo também para o banco.
        builder.HasIndex(product => product.Code).IsUnique().HasFilter("\"Code\" <> '' AND \"HasRepeatedCodes\" = 0");
        builder.HasIndex(product => product.Barcode).IsUnique().HasFilter("\"Barcode\" <> '' AND \"HasRepeatedCodes\" = 0");

        builder.HasOne(product => product.Family)
            .WithMany(family => family.Variations)
            .HasForeignKey(product => product.FamilyId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Property<string>(LabelStudioDbContext.SearchTextColumn).IsRequired();
        builder.HasIndex(LabelStudioDbContext.SearchTextColumn);
    }
}
