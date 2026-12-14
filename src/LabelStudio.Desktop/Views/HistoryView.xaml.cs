using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LabelStudio.Desktop.Controls;
using LabelStudio.Desktop.ViewModels;

namespace LabelStudio.Desktop.Views;

/// <summary>Histórico de impressão.</summary>
public partial class HistoryView : UserControl
{
    public HistoryView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is HistoryViewModel viewModel)
            {
                viewModel.SearchFocusRequested += (_, _) => Ui.FocusAndSelect(Search);
            }
        };
    }

    private HistoryViewModel ViewModel => (HistoryViewModel)DataContext;

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => ViewModel.SetSelection(Table.SelectedItems);

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (TableInput.IsOnRow(e.OriginalSource as DependencyObject))
        {
            TableInput.Run(ViewModel.OpenInEditorCommand);
        }
    }

    private void OnTableKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = e.Key switch
        {
            Key.Enter => TableInput.Run(ViewModel.OpenInEditorCommand),
            Key.Delete => TableInput.Run(ViewModel.DeleteCommand),
            _ => false,
        };
    }
}
