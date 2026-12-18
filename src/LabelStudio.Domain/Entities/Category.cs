using LabelStudio.Domain.Services;

namespace LabelStudio.Domain.Entities;

/// <summary>Categoria de produtos, com um nível de subcategorias.</summary>
public sealed class Category
{
    public const int NameMaxLength = 60;

    public int Id { get; set; }

    public Guid PublicId { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = string.Empty;

    /// <summary>Categoria a que esta subcategoria pertence; nulo nas principais.</summary>
    public int? ParentId { get; set; }

    public Category? Parent { get; set; }

    /// <summary>Categorias desativadas continuam nos produtos que as usam, mas não são oferecidas para novos.</summary>
    public bool IsActive { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    /// <summary>Nome com a categoria principal, como "Camisas › Polo".</summary>
    public string FullName => Parent is null ? Name : $"{Parent.Name} › {Name}";

    public void Normalize() => Name = TextCleaner.Line(Name);

    public override string ToString() => FullName;
}
