using System.Windows.Controls;
using StockManager.Desktop.ViewModels;

namespace StockManager.Desktop.Controls;

/// <summary>Base das telas de lista. O campo de pesquisa precisa se chamar "Search" para receber o foco com Ctrl+F.</summary>
public class ListPageView : UserControl
{
    public ListPageView() => DataContextChanged += (_, e) =>
    {
        if (e.NewValue is IListPage page)
        {
            page.SearchFocusRequested += (_, _) =>
            {
                if (FindName("Search") is TextBox search)
                {
                    Ui.FocusAndSelect(search);
                }
            };
        }
    };
}
