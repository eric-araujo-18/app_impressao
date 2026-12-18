using System.Windows.Controls;
using System.Windows.Input;
using StockManager.Desktop.ViewModels.Dialogs;

namespace StockManager.Desktop.Views.Dialogs;

/// <summary>Escolha do cliente de uma venda. As setas passam da pesquisa para a lista.</summary>
public partial class CustomerPickerDialogView : UserControl
{
    public CustomerPickerDialogView() => InitializeComponent();

    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down && Results.Items.Count > 0)
        {
            Results.SelectedIndex = Math.Max(0, Results.SelectedIndex);
            (Results.ItemContainerGenerator.ContainerFromIndex(Results.SelectedIndex) as ListBoxItem)?.Focus();
            e.Handled = true;
        }
    }

    private void OnResultDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && DataContext is CustomerPickerDialogViewModel { ChooseCommand: var choose } && choose.CanExecute(null))
        {
            choose.Execute(null);
        }
    }
}
