using System.Windows;
using System.Windows.Controls;

namespace LabelStudio.Presentation.Controls;

/// <summary>
/// Liga a senha digitada a uma propriedade da tela. O WPF não permite isso diretamente para que a senha não fique na memória à toa;
/// aqui ela fica só até a conferência, e a tela a apaga em seguida.
/// </summary>
public static class PasswordInput
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text",
        typeof(string),
        typeof(PasswordInput),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnTextChanged));

    public static string GetText(DependencyObject element) => (string)element.GetValue(TextProperty);

    public static void SetText(DependencyObject element, string value) => element.SetValue(TextProperty, value);

    private static void OnTextChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not PasswordBox box)
        {
            return;
        }

        box.PasswordChanged -= OnPasswordChanged;
        var text = e.NewValue as string ?? string.Empty;
        if (box.Password != text)
        {
            box.Password = text;
        }

        box.PasswordChanged += OnPasswordChanged;
    }

    private static void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        var box = (PasswordBox)sender;
        box.SetCurrentValue(TextProperty, box.Password);
    }
}
