using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Presentation.ViewModels.Dialogs;

/// <summary>Pede o usuário e a senha de quem pode autorizar uma ação, sem trocar quem está usando o aplicativo.</summary>
/// <param name="users">Contas.</param>
/// <param name="right">Permissão exigida.</param>
/// <param name="action">O que a pessoa tentou fazer, para completar a frase "não tem permissão para…".</param>
/// <param name="userName">Quem está usando o aplicativo; nulo no LabelStudio, que não pede senha para abrir.</param>
public sealed partial class AuthorizationDialogViewModel(IUserService users, AccessRight right, string action, string? userName)
    : DialogViewModel<UserAccount>
{
    public override string Title => "Autorização necessária";

    public override double Width => 460;

    public override ICommand AcceptCommand => ConfirmCommand;

    public string Message =>
        (string.IsNullOrEmpty(userName) ? $"É preciso autorização para {action}." : $"{userName} não tem permissão para {action}.")
        + $" Quem tem a permissão \"{right.ToDisplayName()}\" pode autorizar com o próprio usuário e senha.";

    public string Note => string.IsNullOrEmpty(userName)
        ? "Fica registrado quem autorizou. A autorização vale só para esta ação."
        : "Fica registrado que a ação foi autorizada. A autorização vale só para esta ação.";

    [ObservableProperty]
    public partial string Login { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Password { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Error { get; private set; } = string.Empty;

    [RelayCommand]
    private async Task ConfirmAsync()
    {
        if (string.IsNullOrWhiteSpace(Login))
        {
            Error = "Informe o usuário de quem vai autorizar.";
            return;
        }

        var result = await users.VerifyAsync(Login, Password, right);
        Password = string.Empty;
        if (result.Succeeded)
        {
            Close(result.Value);
        }
        else
        {
            Error = result.ErrorMessage;
        }
    }
}
