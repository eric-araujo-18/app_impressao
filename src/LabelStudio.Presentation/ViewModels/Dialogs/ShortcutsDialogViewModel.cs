namespace LabelStudio.Presentation.ViewModels.Dialogs;

/// <summary>Grupo de atalhos de teclado.</summary>
public sealed record ShortcutGroup(string Title, IReadOnlyList<ShortcutItem> Items)
{
    /// <summary>Texto que os leitores de tela anunciam quando o grupo aparece.</summary>
    public override string ToString() => Title;
}

public sealed record ShortcutItem(string Keys, string Description)
{
    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"{Keys}: {Description}";
}

/// <summary>Lista dos atalhos de teclado (F1).</summary>
public sealed class ShortcutsDialogViewModel(IReadOnlyList<ShortcutGroup> groups) : DialogViewModel<bool>
{
    public override string Title => "Atalhos de teclado";

    public override double Width => 760;

    public IReadOnlyList<ShortcutGroup> Groups => groups;
}
