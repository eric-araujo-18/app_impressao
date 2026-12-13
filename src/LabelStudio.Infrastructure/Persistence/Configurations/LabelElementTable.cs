using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LabelStudio.Infrastructure.Persistence.Configurations;

internal sealed class LabelElementTable : IEntityTypeConfiguration<LabelElement>
{
    public void Configure(EntityTypeBuilder<LabelElement> builder)
    {
        builder.ToTable("LabelElements");

        // O identificador do elemento é único dentro do modelo: salvar a mesma etiqueta como outro modelo não gera conflito.
        builder.HasKey(element => new { element.LabelTemplateId, element.Id });
        builder.Property(element => element.Id).ValueGeneratedNever();
        builder.Ignore(element => element.Bounds);
        builder.Ignore(element => element.MinimumSideMm);
    }
}
