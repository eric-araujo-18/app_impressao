using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.DTOs;

/// <summary>Escolha de produtos em listas, vendas e relatórios. Tudo o que for nulo não filtra.</summary>
public sealed record CatalogFilter
{
    /// <summary>Nome, código, código de barras, marca, tamanho ou cor.</summary>
    public string? Text { get; init; }

    /// <summary>Categoria, com as subcategorias dela.</summary>
    public int? CategoryId { get; init; }

    public bool WithoutCategory { get; init; }

    /// <summary>Só os desta marca, escrita como no cadastro.</summary>
    public string? Brand { get; init; }

    /// <summary>Só os deste fornecedor, escrito como no cadastro.</summary>
    public string? Supplier { get; init; }

    public bool? IsActive { get; init; }

    public StockLevel? Level { get; init; }

    /// <summary>Só produtos com código repetido ou em branco.</summary>
    public bool NeedsCodes { get; init; }
}

/// <summary>Produto a gravar, com tudo o que precisa entrar na mesma transação.</summary>
public sealed record CatalogSave(ProductFamily Family)
{
    /// <summary>Saldo inicial de variações novas, por <see cref="Product.PublicId"/>. Vira movimentação de estoque.</summary>
    public IReadOnlyDictionary<Guid, decimal> OpeningStock { get; init; } = new Dictionary<Guid, decimal>();

    /// <summary>Número da nota fiscal da compra que trouxe o saldo inicial; vazio quando não há.</summary>
    public string OpeningDocument { get; init; } = string.Empty;

    /// <summary>Preenche códigos em branco com a numeração da loja.</summary>
    public bool GeneratesCodes { get; init; } = true;

    /// <summary>Preenche códigos de barras em branco com um código interno.</summary>
    public bool GeneratesBarcodes { get; init; } = true;

    /// <summary>Foto nova; um conteúdo vazio remove a atual e nulo a mantém.</summary>
    public byte[]? Picture { get; init; }

    public MovementOrigin Origin { get; init; } = MovementOrigin.ProductForm;

    public DateTime SavedAtUtc { get; init; }

    public string SavedBy { get; init; } = string.Empty;
}

/// <summary>Resultado de gravar um produto: o identificador dele ou os problemas encontrados no banco.</summary>
public sealed record CatalogSaveResult(int FamilyId, IReadOnlyList<ValidationIssue> Issues);

/// <param name="Deleted">Registros apagados, por não terem histórico.</param>
/// <param name="Deactivated">Registros desativados, porque aparecem em vendas ou movimentações.</param>
public sealed record CatalogRemoval(int Deleted, int Deactivated);

/// <summary>Valores já usados nos cadastros, oferecidos como sugestão.</summary>
public sealed record CatalogSuggestions(
    IReadOnlyList<string> Brands,
    IReadOnlyList<string> Manufacturers,
    IReadOnlyList<string> Suppliers,
    IReadOnlyList<string> Sizes,
    IReadOnlyList<string> Colors,
    IReadOnlyList<string> Locations);
