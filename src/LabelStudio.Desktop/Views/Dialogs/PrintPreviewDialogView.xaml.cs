using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace LabelStudio.Desktop.Views.Dialogs;

/// <summary>Visualização de impressão.</summary>
public partial class PrintPreviewDialogView : UserControl
{
    public PrintPreviewDialogView() => InitializeComponent();

    /// <summary>A lista abre no fim do painel: sem rolar até ela, pareceria que nada aconteceu.</summary>
    private void OnCommandsExpanded(object sender, RoutedEventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => ((FrameworkElement)sender).BringIntoView());
}
