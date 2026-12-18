using LabelStudio.Application.Services;

namespace StockManager.Desktop.ViewModels;

/// <summary>Opção de categoria em filtros e cadastros.</summary>
/// <param name="Name">Nome apresentado, com a categoria principal nas subcategorias.</param>
/// <param name="Id">Categoria; nulo nas opções gerais.</param>
/// <param name="WithoutCategory">Verdadeiro na opção que reúne os produtos sem categoria.</param>
public sealed record CategoryOption(string Name, int? Id = null, bool WithoutCategory = false)
{
    public static CategoryOption All { get; } = new("Todas as categorias");

    public static CategoryOption None { get; } = new("Sem categoria", WithoutCategory: true);

    /// <summary>Opções de um filtro. Categorias desativadas continuam nele, porque ainda podem ter produtos.</summary>
    /// <param name="categories">Serviço de categorias.</param>
    /// <param name="current">Opções em uso, devolvidas sem troca quando nada mudou.</param>
    public static async Task<IReadOnlyList<CategoryOption>> GetFilterAsync(ICategoryService categories, IReadOnlyList<CategoryOption> current)
    {
        ArgumentNullException.ThrowIfNull(categories);
        IReadOnlyList<CategoryOption> options =
            [All, None, .. (await categories.GetAllAsync()).Select(category => new CategoryOption(category.FullName, category.Id))];
        return options.SequenceEqual(current) ? current : options;
    }

    /// <summary>A mesma escolha entre as opções atuais; "todas" quando a categoria foi excluída.</summary>
    public static CategoryOption Find(IReadOnlyList<CategoryOption> options, CategoryOption? chosen)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.FirstOrDefault(option => option == chosen)
            ?? options.FirstOrDefault(option => option.Id is not null && option.Id == chosen?.Id)
            ?? All;
    }

    /// <summary>Opções para classificar um produto: as ativas e, mesmo desativada, a que ele já usa.</summary>
    public static async Task<IReadOnlyList<CategoryOption>> GetChoicesAsync(ICategoryService categories, int? current)
    {
        ArgumentNullException.ThrowIfNull(categories);
        var usable = (await categories.GetAllAsync())
            .Where(category => category.Id == current || (category.IsActive && category.Parent is not { IsActive: false }));
        return [None, .. usable.Select(category => new CategoryOption(category.FullName, category.Id))];
    }

    /// <summary>Usado por leitores de tela e pela busca por digitação nas listas.</summary>
    public override string ToString() => Name;
}
