using System.Windows;
using System.Windows.Controls;

namespace StockManager.Desktop.Controls;

/// <summary>Linha de formulário: os campos dividem a largura conforme o peso de cada um. Os escondidos não ocupam lugar.</summary>
public sealed class FormRow : Panel
{
    private const double Gap = 12;

    public static readonly DependencyProperty WeightProperty = DependencyProperty.RegisterAttached(
        "Weight", typeof(double), typeof(FormRow), new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    public static double GetWeight(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (double)element.GetValue(WeightProperty);
    }

    public static void SetWeight(DependencyObject element, double value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(WeightProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;
        var height = 0d;
        ForEach(width, (child, _, childWidth) =>
        {
            child.Measure(new Size(childWidth, availableSize.Height));
            height = Math.Max(height, child.DesiredSize.Height);
        });
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        ForEach(finalSize.Width, (child, left, width) => child.Arrange(new Rect(left, 0, width, finalSize.Height)));
        return finalSize;
    }

    private void ForEach(double width, Action<UIElement, double, double> act)
    {
        var children = InternalChildren.Cast<UIElement>().ToList();
        var visible = children.Where(child => child.Visibility != Visibility.Collapsed).ToList();
        var weights = visible.Sum(GetWeight);
        var usable = Math.Max(0, width - (Gap * Math.Max(0, visible.Count - 1)));
        var left = 0d;
        foreach (var child in children)
        {
            if (child.Visibility == Visibility.Collapsed)
            {
                act(child, 0, 0);
                continue;
            }

            var childWidth = weights > 0 ? usable * GetWeight(child) / weights : 0;
            act(child, left, childWidth);
            left += childWidth + Gap;
        }
    }
}
