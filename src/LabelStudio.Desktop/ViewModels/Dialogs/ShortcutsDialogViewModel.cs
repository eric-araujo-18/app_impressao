namespace LabelStudio.Desktop.ViewModels.Dialogs;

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
public sealed class ShortcutsDialogViewModel : DialogViewModel<bool>
{
    public override string Title => "Atalhos de teclado";

    public override double Width => 760;

    public static IReadOnlyList<ShortcutGroup> Groups { get; } =
    [
        new("Geral",
        [
            new("Alt + 1 a 7", "Ir para uma tela"),
            new("Ctrl + N", "Nova etiqueta"),
            new("Ctrl + F", "Pesquisar na lista"),
            new("F1", "Mostrar esta lista"),
            new("Esc", "Fechar a janela aberta"),
        ]),
        new("Etiqueta",
        [
            new("Ctrl + P", "Imprimir"),
            new("Ctrl + Shift + P", "Visualizar impressão"),
            new("Ctrl + S", "Salvar modelo"),
            new("Ctrl + Z", "Desfazer"),
            new("Ctrl + Y", "Refazer"),
            new("Ctrl + R", "Alternar entre editar e resultado"),
        ]),
        new("Elementos selecionados",
        [
            new("Setas", "Mover 0,5 mm"),
            new("Shift + setas", "Mover 5 mm"),
            new("Ctrl + setas", "Mover 0,1 mm"),
            new("Delete", "Ocultar ou excluir"),
            new("Ctrl + D", "Duplicar"),
            new("Ctrl + A", "Selecionar tudo"),
            new("Tab", "Próximo elemento"),
        ]),
        new("Zoom",
        [
            new("Ctrl + roda do mouse", "Aproximar ou afastar"),
            new("Ctrl + 0", "Ajustar à tela"),
            new("Ctrl + 1", "Tamanho real"),
            new("Espaço + arrastar", "Mover a área de desenho"),
            new("Alt ao arrastar", "Ignorar as guias de encaixe"),
        ]),
    ];
}
