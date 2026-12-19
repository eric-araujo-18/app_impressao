using System.Windows.Controls;
using System.Windows.Input;
using StockManager.Desktop.ViewModels;

namespace StockManager.Desktop.Views;

/// <summary>Caixa da loja: abertura, lançamentos, resumo e fechamento.</summary>
public partial class CashView : UserControl
{
    public CashView() => InitializeComponent();

    private CashViewModel? ViewModel => DataContext as CashViewModel;

    /// <summary>Clique duplo num caixa anterior abre os detalhes dele.</summary>
    private void OnHistoryDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is System.Windows.DependencyObject source && ItemsControl.ContainerFromElement((DataGrid)sender, source) is DataGridRow
            && ViewModel?.OpenSessionCommand.CanExecute(null) == true)
        {
            ViewModel.OpenSessionCommand.Execute(null);
        }
    }

    private void OnHistoryKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ViewModel?.OpenSessionCommand.CanExecute(null) == true)
        {
            ViewModel.OpenSessionCommand.Execute(null);
            e.Handled = true;
        }
    }
}
