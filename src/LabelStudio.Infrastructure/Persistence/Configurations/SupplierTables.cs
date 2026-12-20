using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabelStudio.Infrastructure.Persistence.Configurations;

internal sealed class SupplierTable : IEntityTypeConfiguration<Supplier>
{
    /// <summary>Nome sem acentos e em maiúsculas: dois fornecedores não podem ter o mesmo, e é por ele que o nome digitado num produto é achado.</summary>
    internal const string NameKey = "NameKey";

    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.ToTable("Suppliers");
        builder.HasIndex(supplier => supplier.PublicId).IsUnique();
        builder.Property(supplier => supplier.Name).HasMaxLength(Supplier.NameMaxLength);
        builder.Property(supplier => supplier.CompanyName).HasMaxLength(Supplier.CompanyNameMaxLength);
        builder.Property(supplier => supplier.Document).HasMaxLength(TaxDocument.CnpjLength);
        builder.Property(supplier => supplier.ContactName).HasMaxLength(Supplier.ContactMaxLength);
        builder.Property(supplier => supplier.Phone).HasMaxLength(Supplier.PhoneMaxLength);
        builder.Property(supplier => supplier.WhatsApp).HasMaxLength(Supplier.PhoneMaxLength);
        builder.Property(supplier => supplier.Email).HasMaxLength(Supplier.EmailMaxLength);
        builder.Property(supplier => supplier.Address).HasMaxLength(Supplier.AddressMaxLength);
        builder.Property(supplier => supplier.City).HasMaxLength(Supplier.ShortTextMaxLength);
        builder.Property(supplier => supplier.PaymentTerms).HasMaxLength(Supplier.TermsMaxLength);
        builder.Property(supplier => supplier.Notes).HasMaxLength(Supplier.NotesMaxLength);
        builder.HasIndex(supplier => supplier.Document).IsUnique().HasFilter("\"Document\" <> ''");
        builder.Property<string>(NameKey).HasMaxLength(Supplier.NameMaxLength).IsRequired();
        builder.HasIndex(NameKey).IsUnique();
        builder.Property<string>(LabelStudioDbContext.SearchTextColumn).IsRequired();
        builder.HasIndex(LabelStudioDbContext.SearchTextColumn);
    }
}
