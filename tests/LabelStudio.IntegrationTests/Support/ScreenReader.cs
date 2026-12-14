using System.Windows;
using System.Windows.Automation.Peers;

namespace LabelStudio.IntegrationTests.Support;

/// <summary>O que um leitor de tela encontra na janela.</summary>
internal static class ScreenReader
{
    /// <summary>Controles sem nome ou anunciados pelo nome de uma classe do programa.</summary>
    public static IReadOnlyList<string> FindProblems(Window window)
    {
        var problems = new List<string>();
        Inspect(UIElementAutomationPeer.CreatePeerForElement(window), "Janela", problems);
        return [.. problems.Distinct()];
    }

    private static void Inspect(AutomationPeer peer, string path, List<string> problems)
    {
        peer.ResetChildrenCache();
        foreach (var child in peer.GetChildren() ?? [])
        {
            if (child.IsOffscreen())
            {
                continue;
            }

            var name = child.GetName();
            var type = child.GetAutomationControlType();
            if (name.Contains("LabelStudio.", StringComparison.Ordinal) || name.Contains(" { ", StringComparison.Ordinal))
            {
                problems.Add($"{path} > {type}: nome técnico \"{name}\"");
            }
            else if (name.Length == 0 && NeedsName(child, type))
            {
                problems.Add($"{path} > {type} sem nome ({child.GetClassName()} {child.GetAutomationId()})");
            }

            Inspect(child, name.Length > 0 && name.Length < 60 ? $"{path} > {name}" : path, problems);
        }
    }

    private static bool NeedsName(AutomationPeer peer, AutomationControlType type) =>
        peer.IsKeyboardFocusable() && type is AutomationControlType.Button or AutomationControlType.Edit
            or AutomationControlType.ComboBox or AutomationControlType.CheckBox or AutomationControlType.RadioButton
            or AutomationControlType.Slider or AutomationControlType.ListItem or AutomationControlType.DataItem;
}
