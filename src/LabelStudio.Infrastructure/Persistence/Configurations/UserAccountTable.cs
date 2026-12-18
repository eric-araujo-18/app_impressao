using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabelStudio.Infrastructure.Persistence.Configurations;

internal sealed class UserAccountTable : IEntityTypeConfiguration<UserAccount>
{
    public void Configure(EntityTypeBuilder<UserAccount> builder)
    {
        builder.ToTable("UserAccounts");
        builder.HasIndex(user => user.PublicId).IsUnique();
        builder.Property(user => user.Name).HasMaxLength(UserAccount.NameMaxLength);
        builder.Property(user => user.Login).HasMaxLength(UserAccount.LoginMaxLength);
        builder.HasIndex(user => user.Login).IsUnique();
        builder.Property(user => user.PasswordHash).HasMaxLength(UserAccount.HashMaxLength);
        builder.Property(user => user.RecoveryHash).HasMaxLength(UserAccount.HashMaxLength);
        builder.Ignore(user => user.IsAdministrator);
    }
}
