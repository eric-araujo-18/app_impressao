using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using StockManager.Desktop.ViewModels.Dialogs;

namespace StockManager.Desktop.Views.Dialogs;

/// <summary>Cadastro de produto, com as variações em uma tabela editável. As colunas menos usadas aparecem com "Mais opções".</summary>
public partial class ProductEditorView : UserControl
{
    public ProductEditorView()
    {
        InitializeComponent();

        // As colunas da tabela não fazem parte da árvore visual e não enxergam o contexto de dados.
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is ProductEditorViewModel old)
            {
                old.PropertyChanged -= OnEditorChanged;
            }

            if (e.NewValue is ProductEditorViewModel editor)
            {
                editor.PropertyChanged += OnEditorChanged;
            }

            ShowColumns();
        };
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ProductEditorViewModel.ShowsMoreOptions))
        {
            ShowColumns();
        }
    }

    private void ShowColumns()
    {
        var editor = DataContext as ProductEditorViewModel;
        var more = editor?.ShowsMoreOptions == true ? Visibility.Visible : Visibility.Collapsed;
        VariationCode.Visibility = more;
        VariationPromotion.Visibility = more;
        VariationMinimum.Visibility = more;
        VariationActive.Visibility = more;
        VariationCost.Visibility = editor is { ShowsCosts: true, ShowsMoreOptions: true } ? Visibility.Visible : Visibility.Collapsed;
    }
}
