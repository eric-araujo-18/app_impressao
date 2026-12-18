using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabelStudio.Infrastructure.Persistence.Configurations;

internal sealed class CustomerTable : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("Customers");
        builder.HasIndex(customer => customer.PublicId).IsUnique();
        builder.Property(customer => customer.Name).HasMaxLength(Customer.NameMaxLength);
        builder.Property(customer => customer.Email).HasMaxLength(Customer.EmailMaxLength);
        builder.Property(customer => customer.Phone).HasMaxLength(Customer.PhoneMaxLength);
        builder.Property(customer => customer.WhatsApp).HasMaxLength(Customer.PhoneMaxLength);
        builder.Property(customer => customer.Street).HasMaxLength(Customer.AddressMaxLength);
        builder.Property(customer => customer.Notes).HasMaxLength(Customer.NotesMaxLength);
        builder.Ignore(customer => customer.Address);
        builder.HasIndex(customer => customer.Document).IsUnique().HasFilter("\"Document\" <> ''");
        builder.Property<string>(LabelStudioDbContext.SearchTextColumn).IsRequired();
        builder.HasIndex(LabelStudioDbContext.SearchTextColumn);
    }
}
