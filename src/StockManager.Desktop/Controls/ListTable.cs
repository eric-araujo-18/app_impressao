using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using StockManager.Desktop.ViewModels;

namespace StockManager.Desktop.Controls;

/// <summary>
/// Tabela das telas de lista. Liga a seleção à tela, abre com Enter ou dois cliques, exclui com Delete e, quando a lista é relida,
/// mantém marcado e com o foco o que já estava.
/// </summary>
public sealed class ListTable : DataGrid
{
    public static readonly DependencyProperty OpenCommandProperty = DependencyProperty.Register(
        nameof(OpenCommand), typeof(ICommand), typeof(ListTable), new PropertyMetadata(null));

    public static readonly DependencyProperty RemoveCommandProperty = DependencyProperty.Register(
        nameof(RemoveCommand), typeof(ICommand), typeof(ListTable), new PropertyMetadata(null));

    private IListPage? _page;
    private bool _hadFocus;

    public ListTable() => DataContextChanged += (_, e) => Attach(e.NewValue as IListPage);

    /// <summary>Ação de Enter e de dois cliques.</summary>
    public ICommand? OpenCommand
    {
        get => (ICommand?)GetValue(OpenCommandProperty);
        set => SetValue(OpenCommandProperty, value);
    }

    /// <summary>Ação da tecla Delete.</summary>
    public ICommand? RemoveCommand
    {
        get => (ICommand?)GetValue(RemoveCommandProperty);
        set => SetValue(RemoveCommandProperty, value);
    }

    protected override void OnSelectionChanged(SelectionChangedEventArgs e)
    {
        base.OnSelectionChanged(e);
        _page?.SetSelection(SelectedItems);
    }

    protected override void OnMouseDoubleClick(MouseButtonEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnMouseDoubleClick(e);
        if (OpenCommand is { } open && e.ChangedButton == MouseButton.Left && TableInput.IsOnRow(e.OriginalSource as DependencyObject))
        {
            TableInput.Run(open);
        }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPreviewKeyDown(e);

        // Enter e Delete têm outros significados na tabela do WPF, que aqui é somente leitura.
        e.Handled = e.Handled || e.Key switch
        {
            Key.Enter when OpenCommand is { } open => TableInput.Run(open),
            Key.Delete when RemoveCommand is { } remove => TableInput.Run(remove),
            _ => false,
        };
    }

    protected override void OnItemsChanged(System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset)
        {
            _hadFocus = IsKeyboardFocusWithin;
        }

        base.OnItemsChanged(e);
    }

    /// <summary>Ao voltar de um diálogo, o foco chega à própria tabela: ele segue para a linha em que o usuário estava.</summary>
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnGotKeyboardFocus(e);
        if (ReferenceEquals(e.NewFocus, this))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, FocusRow);
        }
    }

    private void Attach(IListPage? page)
    {
        if (_page is not null)
        {
            _page.SelectionRequested -= OnSelectionRequested;
        }

        _page = page;
        if (page is not null)
        {
            page.SelectionRequested += OnSelectionRequested;
        }
    }

    private void OnSelectionRequested(object? sender, IReadOnlyList<object> rows)
    {
        if (SelectionMode == DataGridSelectionMode.Single)
        {
            SelectedItem = rows.Count > 0 ? rows[0] : null;
        }
        else
        {
            SelectedItems.Clear();
            foreach (var row in rows)
            {
                SelectedItems.Add(row);
            }
        }

        if (_hadFocus)
        {
            _hadFocus = false;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, FocusRow);
        }
    }

    private void FocusRow()
    {
        if (Items.Count == 0 || !IsVisible)
        {
            return;
        }

        var item = SelectedItem ?? Items[0];
        ScrollIntoView(item);
        if (ItemContainerGenerator.ContainerFromItem(item) is DataGridRow row)
        {
            row.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
    }
}
