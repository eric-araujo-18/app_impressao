using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Exclusão de uma categoria em uso: pergunta para onde vão os produtos dela.</summary>
/// <param name="name">Categoria a excluir.</param>
/// <param name="productCount">Produtos que ela tem.</param>
/// <param name="destinations">Demais categorias, com a opção de deixar sem categoria em primeiro lugar.</param>
public sealed partial class CategoryDeleteDialogViewModel(string name, int productCount, IReadOnlyList<CategoryOption> destinations)
    : DialogViewModel<CategoryOption>
{
    public override string Title => "Excluir a categoria?";

    public string Message => productCount == 1
        ? $"1 produto está em {name}. Escolha onde ele vai ficar."
        : $"{productCount:N0} produtos estão em {name}. Escolha onde eles vão ficar.";

    public IReadOnlyList<CategoryOption> Destinations => destinations;

    [ObservableProperty]
    public partial CategoryOption Destination { get; set; } = destinations[0];

    [RelayCommand]
    private void Confirm() => Close(Destination);
}
