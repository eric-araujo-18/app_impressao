using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Services;

namespace LabelStudio.Presentation.ViewModels.Dialogs;

/// <summary>Troca a senha de quem está usando o aplicativo.</summary>
public sealed partial class ChangePasswordDialogViewModel(IUserService users) : DialogViewModel<bool>
{
    public override string Title => "Trocar minha senha";

    public override double Width => 440;

    public override ICommand AcceptCommand => ConfirmCommand;

    [ObservableProperty]
    public partial string Current { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Password { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Confirmation { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Error { get; private set; } = string.Empty;

    [RelayCommand]
    private async Task ConfirmAsync()
    {
        var result = await users.ChangePasswordAsync(Current, Password, Confirmation);
        if (result.Succeeded)
        {
            Close(true);
        }
        else
        {
            Current = string.Empty;
            Error = result.ErrorMessage;
        }
    }
}
