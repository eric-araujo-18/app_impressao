using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using StockManager.Desktop.ViewModels;
using StockManager.Desktop.ViewModels.Dialogs;

namespace StockManager.Desktop.Views;

/// <summary>
/// Caixa. Enter na pesquisa acrescenta o produto, como faz o leitor de código de barras; quando a pesquisa encontra vários, a seta para
/// baixo leva à lista, onde Enter ou dois cliques escolhem e devolvem o foco à pesquisa.
/// </summary>
public partial class CheckoutView : UserControl
{
    public CheckoutView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is CheckoutViewModel old)
            {
                old.Finder.MatchesFocusRequested -= OnMatchesFocusRequested;
                old.SearchFocusRequested -= OnSearchFocusRequested;
            }

            if (e.NewValue is CheckoutViewModel checkout)
            {
                checkout.Finder.MatchesFocusRequested += OnMatchesFocusRequested;
                checkout.SearchFocusRequested += OnSearchFocusRequested;
            }
        };
    }

    private CheckoutViewModel? Checkout => DataContext as CheckoutViewModel;

    private async void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && Checkout is { } checkout)
        {
            e.Handled = true;

            // O texto vai para a tela antes da pesquisa, sem esperar o intervalo da digitação.
            ProductSearch.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            if (await checkout.AddTypedAsync())
            {
                FocusSearch();
            }
        }
        else if (e.Key == Key.Down && Matches.Items.Count > 0)
        {
            e.Handled = true;
            FocusMatches();
        }
    }

    /// <summary>Enter na quantidade acrescenta o produto, como na pesquisa.</summary>
    private void OnQuantityKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && Checkout?.AddTypedProductCommand is { } add)
        {
            e.Handled = true;
            (e.OriginalSource as UIElement)?.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            add.Execute(null);
        }
    }

    private void OnMatchesKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Matches.SelectedItem is ProductMatch match)
        {
            e.Handled = true;
            Choose(match);
        }
        else if (e.Key == Key.Up && Matches.SelectedIndex <= 0)
        {
            e.Handled = true;
            FocusSearch();
        }
    }

    private void OnMatchDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && Matches.SelectedItem is ProductMatch match && IsOnRow(e.OriginalSource as DependencyObject))
        {
            Choose(match);
        }
    }

    /// <summary>Delete tira da venda o item marcado, a não ser que o foco esteja num campo.</summary>
    private void OnLinesKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete && e.OriginalSource is not TextBox && Checkout?.RemoveLineCommand is { } remove && remove.CanExecute(null))
        {
            e.Handled = true;
            remove.Execute(null);
        }
    }

    private void Choose(ProductMatch match)
    {
        if (Checkout?.AddMatchCommand is { } add && add.CanExecute(match))
        {
            add.Execute(match);
        }
    }

    private void OnMatchesFocusRequested(object? sender, EventArgs e) => Dispatcher.BeginInvoke(FocusMatches);

    private void OnSearchFocusRequested(object? sender, EventArgs e) => Dispatcher.BeginInvoke(FocusSearch);

    private void FocusMatches()
    {
        if (Matches.Items.Count == 0)
        {
            return;
        }

        Matches.SelectedIndex = Math.Max(0, Matches.SelectedIndex);
        Matches.ScrollIntoView(Matches.SelectedItem);
        Matches.UpdateLayout();
        (Matches.ItemContainerGenerator.ContainerFromIndex(Matches.SelectedIndex) as DataGridRow)?.Focus();
    }

    private void FocusSearch()
    {
        if (IsVisible)
        {
            ProductSearch.Focus();
            ProductSearch.SelectAll();
        }
    }

    private static bool IsOnRow(DependencyObject? source)
    {
        for (var element = source; element is not null; element = System.Windows.Media.VisualTreeHelper.GetParent(element))
        {
            if (element is DataGridRow)
            {
                return true;
            }
        }

        return false;
    }
}
