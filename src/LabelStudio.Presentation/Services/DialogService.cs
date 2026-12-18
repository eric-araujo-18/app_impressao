using System.Collections.ObjectModel;
using LabelStudio.Presentation.ViewModels.Dialogs;

namespace LabelStudio.Presentation.Services;

/// <summary>Diálogos exibidos dentro da própria janela, empilhados quando um abre outro.</summary>
public sealed class DialogService
{
    public ObservableCollection<DialogViewModel> Open { get; } = [];

    /// <summary>Mostra o diálogo e aguarda o fechamento.</summary>
    /// <returns>O resultado, ou o valor padrão quando o usuário cancela.</returns>
    public async Task<T?> ShowAsync<T>(DialogViewModel<T> dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        Open.Add(dialog);
        try
        {
            return await dialog.Completion;
        }
        finally
        {
            Open.Remove(dialog);
        }
    }

    /// <summary>Fecha todos os diálogos sem resultado e sem perguntas, do mais recente ao primeiro.</summary>
    public void AbandonAll()
    {
        foreach (var dialog in Open.Reverse().ToList())
        {
            dialog.Abandon();
        }
    }

    /// <summary>Pede confirmação antes de uma ação que não pode ser desfeita.</summary>
    public Task<bool> ConfirmAsync(string title, string message, string confirmText, bool isDestructive = false) =>
        ShowAsync(new MessageDialogViewModel(title, message, confirmText, "Cancelar", isDestructive));

    public Task AlertAsync(string title, string message) =>
        ShowAsync(new MessageDialogViewModel(title, message, "Entendi", cancelText: null, isDestructive: false));
}
