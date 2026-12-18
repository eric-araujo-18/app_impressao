using System.Windows;
using System.Windows.Controls;

namespace LabelStudio.Presentation.Controls;

/// <summary>
/// Mostra uma página por vez e mantém as já visitadas na memória: voltar a uma tela é imediato e preserva rolagem, seleção
/// e zoom.
/// </summary>
public sealed class PageHost : Grid
{
    public static readonly DependencyProperty PageProperty = DependencyProperty.Register(
        nameof(Page), typeof(object), typeof(PageHost), new PropertyMetadata(null, (d, e) => ((PageHost)d).Show(e.NewValue)));

    private readonly Dictionary<object, ContentPresenter> _views = [];

    public object? Page
    {
        get => GetValue(PageProperty);
        set => SetValue(PageProperty, value);
    }

    private void Show(object? page)
    {
        foreach (var view in _views.Values)
        {
            view.Visibility = Visibility.Collapsed;
        }

        if (page is null)
        {
            return;
        }

        if (!_views.TryGetValue(page, out var current))
        {
            current = new ContentPresenter { Content = page };
            _views.Add(page, current);
            Children.Add(current);
        }

        current.Visibility = Visibility.Visible;
    }
}
