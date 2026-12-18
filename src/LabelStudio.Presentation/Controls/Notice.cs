using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace LabelStudio.Presentation.Controls;

/// <summary>Tom de uma mensagem em destaque.</summary>
public enum NoticeTone
{
    Info,
    Success,
    Warning,
    Danger,
}

/// <summary>
/// Mensagem em destaque dentro de uma tela, com uma ação opcional no conteúdo. Some quando não há texto e é lida em voz alta
/// pelos leitores de tela quando muda.
/// </summary>
public sealed class Notice : ContentControl
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text), typeof(string), typeof(Notice), new PropertyMetadata(string.Empty, (d, _) => ((Notice)d).Announce()));

    public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(
        nameof(Tone), typeof(NoticeTone), typeof(Notice), new PropertyMetadata(NoticeTone.Info));

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public NoticeTone Tone
    {
        get => (NoticeTone)GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new NoticePeer(this);

    private void Announce()
    {
        if (!string.IsNullOrEmpty(Text) && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
        {
            UIElementAutomationPeer.CreatePeerForElement(this)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    private sealed class NoticePeer(Notice owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetNameCore() => ((Notice)Owner).Text;

        protected override string GetClassNameCore() => nameof(Notice);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override AutomationLiveSetting GetLiveSettingCore() => AutomationLiveSetting.Assertive;
    }
}
