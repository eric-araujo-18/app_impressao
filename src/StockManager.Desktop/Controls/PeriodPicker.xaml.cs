using System.Windows.Controls;

namespace StockManager.Desktop.Controls;

/// <summary>Escolha de período para filtros; o DataContext é um <see cref="ViewModels.PeriodFilter"/>.</summary>
public partial class PeriodPicker : UserControl
{
    public PeriodPicker() => InitializeComponent();
}
