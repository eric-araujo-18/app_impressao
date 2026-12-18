using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;

namespace LabelStudio.Presentation.ViewModels;

/// <summary>O que a tela de entrada está pedindo.</summary>
public enum SignInMode
{
    /// <summary>Ainda não há usuários: cria o administrador da loja.</summary>
    CreateAdministrator,

    SignIn,

    /// <summary>Troca a senha esquecida de um administrador pelo código de recuperação.</summary>
    Recover,

    /// <summary>Mostra o código de recuperação novo, para ser anotado.</summary>
    ShowCode,
}

/// <summary>Tela que cobre a janela até alguém entrar: na abertura, ao sair e depois de um tempo sem uso.</summary>
public sealed partial class SignInViewModel : ObservableObject
{
    private readonly IUserService _users;
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <param name="users">Contas.</param>
    /// <param name="appName">Nome do aplicativo.</param>
    /// <param name="appIcon">Ícone do aplicativo.</param>
    /// <param name="hasAccounts">Falso quando o primeiro administrador ainda vai ser criado.</param>
    /// <param name="notice">Motivo de estar na tela, como o bloqueio por falta de uso.</param>
    /// <param name="login">Usuário já preenchido.</param>
    public SignInViewModel(IUserService users, string appName, ImageSource appIcon, bool hasAccounts, string notice = "", string login = "")
    {
        _users = users;
        AppName = appName;
        AppIcon = appIcon;
        Notice = notice;
        Login = login;
        Mode = hasAccounts ? SignInMode.SignIn : SignInMode.CreateAdministrator;
    }

    public string AppName { get; }

    public ImageSource AppIcon { get; }

    /// <summary>Concluída quando alguém entrou.</summary>
    public Task Completion => _completion.Task;

    [ObservableProperty]
    [NotifyPropertyChangedFor(
        nameof(Heading), nameof(Explanation), nameof(SubmitText), nameof(PasswordLabel), nameof(IsCreating), nameof(IsSigningIn),
        nameof(IsRecovering), nameof(IsShowingCode), nameof(AsksCredentials), nameof(NeedsConfirmation))]
    public partial SignInMode Mode { get; private set; }

    /// <summary>Motivo de estar na tela, como o bloqueio por falta de uso.</summary>
    [ObservableProperty]
    public partial string Notice { get; private set; }

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Login { get; set; }

    [ObservableProperty]
    public partial string Password { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Confirmation { get; set; } = string.Empty;

    /// <summary>Código de recuperação digitado.</summary>
    [ObservableProperty]
    public partial string Code { get; set; } = string.Empty;

    /// <summary>Código de recuperação novo, para ser anotado.</summary>
    [ObservableProperty]
    public partial string NewCode { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Error { get; private set; } = string.Empty;

    public bool IsCreating => Mode == SignInMode.CreateAdministrator;

    public bool IsSigningIn => Mode == SignInMode.SignIn;

    public bool IsRecovering => Mode == SignInMode.Recover;

    public bool IsShowingCode => Mode == SignInMode.ShowCode;

    public bool AsksCredentials => Mode != SignInMode.ShowCode;

    public bool NeedsConfirmation => Mode is SignInMode.CreateAdministrator or SignInMode.Recover;

    public string Heading => Mode switch
    {
        SignInMode.CreateAdministrator => "Crie o administrador da loja",
        SignInMode.Recover => "Recuperar a senha do administrador",
        SignInMode.ShowCode => "Anote o código de recuperação",
        _ => $"Entrar no {AppName}",
    };

    public string Explanation => Mode switch
    {
        SignInMode.CreateAdministrator => "O administrador pode tudo: cadastra os funcionários e escolhe o que eles podem fazer. A partir daí o "
            + "LabelStudio continua imprimindo sem senha, mas pede a autorização de alguém para alterar ou excluir produtos.",
        SignInMode.Recover => "Digite o código de recuperação anotado quando a conta foi criada e escolha uma senha nova. Funcionários que "
            + "esqueceram a senha pedem a um administrador para trocá-la.",
        SignInMode.ShowCode => "Com este código o administrador troca a própria senha se esquecê-la. Anote-o em papel e guarde longe do "
            + "computador: ele vale uma única vez e não será mostrado de novo. Se perdê-lo, gere outro no menu do usuário.",
        _ => "Use o nome de usuário e a senha que o administrador da loja cadastrou para você.",
    };

    public string SubmitText => Mode switch
    {
        SignInMode.CreateAdministrator => "Criar e entrar",
        SignInMode.Recover => "Trocar a senha e entrar",
        SignInMode.ShowCode => "Anotei o código, continuar",
        _ => "Entrar",
    };

    public string PasswordLabel => Mode == SignInMode.Recover ? "Senha nova" : "Senha";

    [RelayCommand]
    private async Task SubmitAsync()
    {
        Error = string.Empty;
        switch (Mode)
        {
            case SignInMode.CreateAdministrator:
                ShowCode(await _users.CreateAdministratorAsync(new NewAccount(Name, Login, Password, Confirmation)));
                break;
            case SignInMode.Recover:
                ShowCode(await _users.RecoverAsync(Login, Code, Password, Confirmation));
                break;
            case SignInMode.ShowCode:
                Finish();
                break;
            default:
                var result = await _users.SignInAsync(Login, Password);
                if (result.Succeeded)
                {
                    Finish();
                }
                else
                {
                    Password = string.Empty;
                    Error = result.ErrorMessage;
                }

                break;
        }
    }

    [RelayCommand]
    private void Recover()
    {
        ClearSecrets();
        Error = string.Empty;
        Mode = SignInMode.Recover;
    }

    [RelayCommand]
    private void BackToSignIn()
    {
        ClearSecrets();
        Error = string.Empty;
        Mode = SignInMode.SignIn;
    }

    private void ShowCode(OperationResult<string> result)
    {
        if (!result.Succeeded)
        {
            Error = result.ErrorMessage;
            return;
        }

        ClearSecrets();
        Notice = string.Empty;
        NewCode = result.Value!;
        Mode = SignInMode.ShowCode;
    }

    private void Finish()
    {
        ClearSecrets();
        NewCode = string.Empty;
        _completion.TrySetResult();
    }

    private void ClearSecrets()
    {
        Password = string.Empty;
        Confirmation = string.Empty;
        Code = string.Empty;
    }
}
