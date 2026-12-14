using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using LabelStudio.Desktop.ViewModels.Editor;

namespace LabelStudio.Desktop.Views.Editor;

/// <summary>Aba "Aparência" do editor.</summary>
public partial class ElementPanel : UserControl
{
    public ElementPanel()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is ElementPanelViewModel previous)
        {
            previous.TextFocusRequested -= OnTextFocusRequested;
        }

        if (e.NewValue is ElementPanelViewModel current)
        {
            current.TextFocusRequested += OnTextFocusRequested;
        }
    }

    /// <summary>Espera a aba aparecer e leva o foco ao texto livre.</summary>
    private void OnTextFocusRequested(object? sender, EventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        FreeText.BringIntoView();
        FreeText.Focus();
        FreeText.SelectAll();
    });
}
