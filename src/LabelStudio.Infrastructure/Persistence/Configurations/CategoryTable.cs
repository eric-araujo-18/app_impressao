using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabelStudio.Infrastructure.Persistence.Configurations;

internal sealed class CategoryTable : IEntityTypeConfiguration<Category>
{
    public void Configure(EntityTypeBuilder<Category> builder)
    {
        builder.ToTable("Categories");
        builder.HasIndex(category => category.PublicId).IsUnique();
        builder.Property(category => category.Name).HasMaxLength(Category.NameMaxLength);
        builder.HasOne(category => category.Parent)
            .WithMany()
            .HasForeignKey(category => category.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        // Para o SQLite dois nulos são diferentes: um índice só não impediria categorias principais com o mesmo nome.
        builder.Property<string>(LabelStudioDbContext.SearchTextColumn).IsRequired();
        builder.HasIndex(LabelStudioDbContext.SearchTextColumn)
            .HasDatabaseName("IX_Categories_SearchText_TopLevel")
            .IsUnique()
            .HasFilter("\"ParentId\" IS NULL");
        builder.HasIndex(nameof(Category.ParentId), LabelStudioDbContext.SearchTextColumn)
            .IsUnique()
            .HasFilter("\"ParentId\" IS NOT NULL");
    }
}
