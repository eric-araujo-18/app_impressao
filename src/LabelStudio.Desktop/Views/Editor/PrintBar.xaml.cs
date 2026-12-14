using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace LabelStudio.Desktop.Views.Editor;

/// <summary>Rodapé do editor. Em janelas estreitas, as ações secundárias mostram só o ícone.</summary>
public partial class PrintBar : UserControl
{
    private const double NarrowWidth = 1090;

    private static readonly DependencyPropertyKey IsNarrowKey = DependencyProperty.RegisterReadOnly(
        nameof(IsNarrow), typeof(bool), typeof(PrintBar), new PropertyMetadata(false));

    public static readonly DependencyProperty IsNarrowProperty = IsNarrowKey.DependencyProperty;

    public PrintBar() => InitializeComponent();

    public bool IsNarrow => (bool)GetValue(IsNarrowProperty);

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        SetValue(IsNarrowKey, ActualWidth < NarrowWidth);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && IssueList.IsOpen)
        {
            IssueList.SetCurrentValue(Popup.IsOpenProperty, false);
            e.Handled = true;
        }
    }

    private void OnIssueListOpened(object? sender, EventArgs e) => IssuesButton.IsHitTestVisible = false;

    /// <summary>
    /// Um clique fora da lista a fecha e em seguida é entregue ao que está embaixo. O botão só volta a receber cliques depois
    /// disso; do contrário, clicar nele para fechar a lista a abriria de novo.
    /// </summary>
    private void OnIssueListClosed(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => IssuesButton.IsHitTestVisible = true);
}
