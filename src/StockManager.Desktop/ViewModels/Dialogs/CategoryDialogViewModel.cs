using CommunityToolkit.Mvvm.ComponentModel;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Cadastro de uma categoria ou subcategoria.</summary>
public sealed partial class CategoryDialogViewModel : EditorDialogViewModel<Category>
{
    private static readonly CategoryOption Main = new("Nenhuma: é uma categoria principal");

    private readonly Category _category;
    private readonly ICategoryService _categories;

    /// <param name="category">Categoria a editar, ou uma nova.</param>
    /// <param name="all">Todas as categorias, entre as quais a principal é escolhida.</param>
    /// <param name="categories">Serviço de categorias.</param>
    /// <param name="dialogs">Diálogos.</param>
    public CategoryDialogViewModel(Category category, IReadOnlyList<Category> all, ICategoryService categories, DialogService dialogs)
        : base(dialogs)
    {
        ArgumentNullException.ThrowIfNull(category);
        ArgumentNullException.ThrowIfNull(all);
        _category = category;
        _categories = categories;
        HasChildren = all.Any(other => other.ParentId == category.Id);
        Parents =
        [
            Main,
            .. all
                .Where(other => other.ParentId is null && other.Id != category.Id && (other.IsActive || other.Id == category.ParentId))
                .Select(other => new CategoryOption(other.Name, other.Id)),
        ];
        Parent = Parents.FirstOrDefault(option => option.Id == category.ParentId) ?? Main;
        Name = category.Name;
        IsCategoryActive = category.IsActive;
        TrackChanges();
    }

    public override string Title => (_category.Id, _category.ParentId) switch
    {
        (0, null) => "Nova categoria",
        (0, _) => "Nova subcategoria",
        _ => "Editar categoria",
    };

    public IReadOnlyList<CategoryOption> Parents { get; }

    /// <summary>Com subcategorias, ela não pode passar a ser subcategoria de outra.</summary>
    public bool HasChildren { get; }

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial CategoryOption Parent { get; set; }

    [ObservableProperty]
    public partial bool IsCategoryActive { get; set; }

    protected override async Task<OperationResult<Category>> SubmitAsync()
    {
        var edited = new Category
        {
            Id = _category.Id,
            PublicId = _category.PublicId,
            CreatedAtUtc = _category.CreatedAtUtc,
            Name = Name,
            ParentId = Parent?.Id,
            IsActive = IsCategoryActive,
        };
        var result = await _categories.SaveAsync(edited);
        if (!result.Succeeded)
        {
            return Operation.Failure<Category>(result.Issues);
        }

        // Quem abriu a janela mostra o nome completo, com a categoria principal.
        edited.Parent = edited.ParentId is null ? null : new Category { Id = edited.ParentId.Value, Name = Parent!.Name };
        return Operation.Success(edited);
    }
}
