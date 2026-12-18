using System.Windows;
using System.Windows.Controls;

namespace StockManager.Desktop.Controls;

/// <summary>Significado da cor de uma situação. O texto sempre diz o mesmo que a cor.</summary>
public enum BadgeTone
{
    Neutral,
    Success,
    Info,
    Warning,
    Danger,
}

/// <summary>Situação de um registro em uma lista, como "Estoque baixo".</summary>
public sealed class StatusBadge : Control
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(StatusBadge), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(
        nameof(Tone), typeof(BadgeTone), typeof(StatusBadge), new PropertyMetadata(BadgeTone.Neutral));

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public BadgeTone Tone
    {
        get => (BadgeTone)GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }
}
