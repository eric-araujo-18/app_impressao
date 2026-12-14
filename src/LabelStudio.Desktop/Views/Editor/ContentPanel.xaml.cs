using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using LabelStudio.Desktop.ViewModels.Editor;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Desktop.Views.Editor;

/// <summary>Aba "Dados" do editor.</summary>
public partial class ContentPanel : UserControl
{
    public ContentPanel()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is ContentPanelViewModel previous)
        {
            previous.FocusRequested -= OnFocusRequested;
        }

        if (e.NewValue is ContentPanelViewModel current)
        {
            current.FocusRequested += OnFocusRequested;
        }
    }

    /// <summary>Espera a aba aparecer e leva o foco ao valor do campo.</summary>
    private void OnFocusRequested(object? sender, ElementKind kind) => Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        var viewModel = (ContentPanelViewModel)DataContext;
        var field = viewModel.Fields.First(item => item.Kind == kind);
        if (FieldList.ItemContainerGenerator.ContainerFromItem(field) is ContentPresenter container
            && container.ContentTemplate.FindName("Value", container) is TextBox box)
        {
            box.BringIntoView();
            box.Focus();
            box.SelectAll();
        }
    });
}
