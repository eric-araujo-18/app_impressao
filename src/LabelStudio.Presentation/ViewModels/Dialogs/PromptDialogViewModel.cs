using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace LabelStudio.Presentation.ViewModels.Dialogs;

/// <summary>Pede um texto curto. A validação devolve a mensagem de erro, ou vazio quando o texto foi aceito.</summary>
public sealed partial class PromptDialogViewModel(
    string title,
    string label,
    string initialText,
    string confirmText,
    int maxLength,
    Func<string, Task<string>> submit) : DialogViewModel<bool>
{
    public override string Title => title;

    public override double Width => 440;

    public override ICommand AcceptCommand => ConfirmCommand;

    public string Label => label;

    public string ConfirmText => confirmText;

    public int MaxLength => maxLength;

    [ObservableProperty]
    public partial string Text { get; set; } = initialText;

    [ObservableProperty]
    public partial string Error { get; private set; } = string.Empty;

    partial void OnTextChanged(string value) => Error = string.Empty;

    [RelayCommand]
    private async Task ConfirmAsync()
    {
        Error = await submit(Text);
        if (Error.Length == 0)
        {
            Close(true);
        }
    }
}
