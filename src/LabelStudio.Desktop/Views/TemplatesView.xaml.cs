using System.Windows.Controls;
using LabelStudio.Desktop.Controls;
using LabelStudio.Desktop.ViewModels;

namespace LabelStudio.Desktop.Views;

/// <summary>Modelos salvos.</summary>
public partial class TemplatesView : UserControl
{
    public TemplatesView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is TemplatesViewModel viewModel)
            {
                viewModel.SearchFocusRequested += (_, _) => Ui.FocusAndSelect(Search);
            }
        };
    }
}
