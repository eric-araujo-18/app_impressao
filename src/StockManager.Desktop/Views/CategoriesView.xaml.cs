using System.ComponentModel;
using System.Windows;
using StockManager.Desktop.Controls;
using StockManager.Desktop.ViewModels;

namespace StockManager.Desktop.Views;

/// <summary>Categorias e subcategorias de produtos.</summary>
public partial class CategoriesView : ListPageView
{
    public CategoriesView()
    {
        InitializeComponent();

        // As colunas da tabela não fazem parte da árvore visual e não enxergam o contexto de dados.
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is CategoriesViewModel old)
            {
                old.PropertyChanged -= OnViewModelChanged;
            }

            if (e.NewValue is CategoriesViewModel current)
            {
                current.PropertyChanged += OnViewModelChanged;
                ShowCosts(current);
            }
        };
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CategoriesViewModel.ShowsCosts) && sender is CategoriesViewModel viewModel)
        {
            ShowCosts(viewModel);
        }
    }

    private void ShowCosts(CategoriesViewModel viewModel) =>
        CostColumn.Visibility = viewModel.ShowsCosts ? Visibility.Visible : Visibility.Collapsed;
}
