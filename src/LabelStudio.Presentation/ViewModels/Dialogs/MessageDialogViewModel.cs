using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;

namespace LabelStudio.Presentation.ViewModels.Dialogs;

/// <summary>Mensagem com uma ou duas opções.</summary>
public sealed partial class MessageDialogViewModel(string title, string message, string confirmText, string? cancelText, bool isDestructive)
    : DialogViewModel<bool>
{
    public override string Title => title;

    public override double Width => 440;

    public override ICommand AcceptCommand => ConfirmCommand;

    public string Message => message;

    public string ConfirmText => confirmText;

    public string CancelText => cancelText ?? string.Empty;

    public bool IsDestructive => isDestructive;

    [RelayCommand]
    private void Confirm() => Close(true);
}
