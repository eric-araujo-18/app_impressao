using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace LabelStudio.Presentation.Controls;

/// <summary>
/// Campo de formulário: rótulo, controle e explicação opcional. O rótulo também identifica o controle para leitores de tela.
/// </summary>
public sealed class Field : ContentControl
{
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(Field), new PropertyMetadata(string.Empty, (d, _) => ((Field)d).NameContent()));

    public static readonly DependencyProperty HintProperty = DependencyProperty.Register(
        nameof(Hint), typeof(string), typeof(Field), new PropertyMetadata(string.Empty));

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <summary>Explicação curta mostrada junto ao controle.</summary>
    public string Hint
    {
        get => (string)GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        NameContent();
    }

    private void NameContent()
    {
        if (Content is DependencyObject control && Label.Length > 0)
        {
            AutomationProperties.SetName(control, Label);
        }
    }
}
