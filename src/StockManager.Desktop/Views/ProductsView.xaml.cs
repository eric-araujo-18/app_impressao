using StockManager.Desktop.Controls;
using StockManager.Desktop.ViewModels;

namespace StockManager.Desktop.Views;

/// <summary>Cadastro de produtos: a lista no alto e o formulário embaixo.</summary>
public partial class ProductsView : ListPageView
{
    public ProductsView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is ProductsViewModel page)
            {
                // Depois de Novo e de Cadastrar, o próximo código de barras pode ser lido direto.
                page.Form.FocusRequested += (_, _) => Ui.FocusAndSelect(BarcodeBox);
            }
        };
    }
}
