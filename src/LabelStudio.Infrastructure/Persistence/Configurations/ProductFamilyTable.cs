using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabelStudio.Infrastructure.Persistence.Configurations;

internal sealed class ProductFamilyTable : IEntityTypeConfiguration<ProductFamily>
{
    public void Configure(EntityTypeBuilder<ProductFamily> builder)
    {
        builder.ToTable("ProductFamilies");
        builder.HasIndex(family => family.PublicId).IsUnique();
        builder.Property(family => family.Name).HasMaxLength(Product.NameMaxLength);
        builder.Property(family => family.Code).HasMaxLength(Product.CodeMaxLength).UseCollation("NOCASE");
        builder.Property(family => family.Description).HasMaxLength(ProductFamily.DescriptionMaxLength);
        builder.Property(family => family.Brand).HasMaxLength(ProductFamily.BrandMaxLength);
        builder.Property(family => family.Manufacturer).HasMaxLength(ProductFamily.ManufacturerMaxLength);
        builder.Property(family => family.Supplier).HasMaxLength(ProductFamily.SupplierMaxLength);
        builder.Property(family => family.Location).HasMaxLength(ProductFamily.LocationMaxLength);
        builder.Property(family => family.Dimensions).HasMaxLength(ProductFamily.DimensionsMaxLength);
        builder.Property(family => family.Notes).HasMaxLength(ProductFamily.NotesMaxLength);
        builder.Property(family => family.Cost).HasCents();
        builder.Property(family => family.Price).HasCents();
        builder.Property(family => family.PromotionalPrice).HasCents();
        builder.Property(family => family.WholesalePrice).HasCents();
        builder.Property(family => family.WholesaleMinimum).HasThousandths().HasDefaultValue(0m);
        builder.Property(family => family.MinimumStock).HasThousandths();
        builder.Property(family => family.MaximumStock).HasThousandths();
        builder.Property(family => family.WeightKg).HasThousandths().HasColumnName("WeightGrams");
        builder.Property(family => family.Version).IsConcurrencyToken();

        // A exclusividade do código é conferida ao gravar, porque ele também não pode repetir o de uma variação de outro produto.
        builder.HasIndex(family => family.Code);
        builder.HasOne(family => family.Category)
            .WithMany()
            .HasForeignKey(family => family.CategoryId)
            .OnDelete(DeleteBehavior.Restrict);
        // Sem chave estrangeira de propósito: incluí-la obrigaria o SQLite a recriar a tabela, o que reiniciaria a numeração dos produtos.
        // Um fornecedor ligado a produtos nunca é apagado, só desativado.
        builder.HasIndex(family => family.SupplierId);
        builder.HasOne<Picture>()
            .WithMany()
            .HasForeignKey(family => family.PictureId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Property<string>(LabelStudioDbContext.SearchTextColumn).IsRequired();
        builder.HasIndex(LabelStudioDbContext.SearchTextColumn);
    }
}
