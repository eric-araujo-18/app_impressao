namespace StockManager.Desktop.ViewModels;

/// <summary>Atalhos de teclado mostrados em F1.</summary>
public static class StoreShortcuts
{
    public static IReadOnlyList<ShortcutGroup> Groups { get; } =
    [
        new("Em qualquer tela",
        [
            new("Alt+1 a Alt+9 e Alt+0", "Abrir um módulo da barra do alto"),
            new("F5", "Atualizar os dados"),
            new("F1", "Mostrar esta lista"),
            new("Esc", "Fechar a janela aberta"),
            new("Enter", "Confirmar a janela aberta"),
        ]),
        new("Nas listas",
        [
            new("Ctrl+F", "Pesquisar"),
            new("Ctrl+N", "Novo cadastro"),
            new("Enter", "Abrir o registro"),
            new("Delete", "Excluir"),
            new("Ctrl+A", "Selecionar todos da página"),
            new("Ctrl+C", "Copiar as linhas selecionadas"),
        ]),
        new("Na Nova venda e em Etiquetas",
        [
            new("Enter", "Acrescentar o produto pesquisado ou lido no leitor"),
            new("F2", "Finalizar a venda ou mandar as etiquetas ao LabelStudio"),
            new("F3", "Escolher o cliente da venda"),
            new("Delete", "Tirar da lista o item marcado"),
        ]),
        new("Em Configurações",
        [
            new("Ctrl+S", "Salvar as alterações"),
        ]),
    ];
}
