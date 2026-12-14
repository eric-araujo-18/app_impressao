using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LabelStudio.Desktop.Controls;
using LabelStudio.Desktop.ViewModels;

namespace LabelStudio.Desktop.Views;

/// <summary>Cadastro de produtos.</summary>
public partial class ProductsView : UserControl
{
    public ProductsView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is ProductsViewModel viewModel)
            {
                viewModel.SearchFocusRequested += (_, _) => Ui.FocusAndSelect(Search);
            }
        };
    }

    private ProductsViewModel ViewModel => (ProductsViewModel)DataContext;

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => ViewModel.SetSelection(Table.SelectedItems);

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (TableInput.IsOnRow(e.OriginalSource as DependencyObject))
        {
            TableInput.Run(ViewModel.EditCommand);
        }
    }

    private void OnTableKeyDown(object sender, KeyEventArgs e)
    {
        // Enter e Delete têm outros significados na tabela do WPF, que aqui é somente leitura.
        e.Handled = e.Key switch
        {
            Key.Enter => TableInput.Run(ViewModel.EditCommand),
            Key.Delete => TableInput.Run(ViewModel.DeleteCommand),
            _ => false,
        };
    }
}
