using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabelStudio.Infrastructure.Persistence.Configurations;

internal sealed class LabelTemplateTable : IEntityTypeConfiguration<LabelTemplate>
{
    public void Configure(EntityTypeBuilder<LabelTemplate> builder)
    {
        builder.ToTable("LabelTemplates");
        builder.Property(template => template.Name).HasMaxLength(LabelTemplate.NameMaxLength);
        builder.Property(template => template.Description).HasMaxLength(LabelTemplate.DescriptionMaxLength);
        builder.Property<string>(LabelStudioDbContext.SearchTextColumn).IsRequired();
        builder.HasIndex(LabelStudioDbContext.SearchTextColumn).IsUnique();
        builder.HasMany(template => template.Elements)
            .WithOne()
            .HasForeignKey(element => element.LabelTemplateId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
