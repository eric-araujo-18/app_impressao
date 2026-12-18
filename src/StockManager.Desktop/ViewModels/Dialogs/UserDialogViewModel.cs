using CommunityToolkit.Mvvm.ComponentModel;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Cadastro de um usuário: nome, usuário para entrar, função, senha e situação.</summary>
public sealed partial class UserDialogViewModel : EditorDialogViewModel<UserAccount>
{
    private readonly UserAccount _user;
    private readonly IUserService _users;

    /// <param name="user">Usuário a editar, ou um novo.</param>
    /// <param name="isSelf">Verdadeiro quando é quem está usando o aplicativo, que não pode se desativar nem deixar de ser administrador.</param>
    /// <param name="users">Contas.</param>
    /// <param name="dialogs">Diálogos.</param>
    public UserDialogViewModel(UserAccount user, bool isSelf, IUserService users, DialogService dialogs)
        : base(dialogs)
    {
        ArgumentNullException.ThrowIfNull(user);
        _user = user;
        _users = users;
        IsSelf = isSelf;
        Name = user.Name;
        Login = user.Login;
        Role = Roles.First(choice => choice.Value == user.Role);
        IsUserActive = user.IsActive;
        TrackChanges();
    }

    public static IReadOnlyList<Choice<UserRole>> Roles { get; } =
    [
        new(UserRole.Employee, UserRole.Employee.ToDisplayName(), "Faz o que a loja liberou para os funcionários; o resto, só com autorização."),
        new(UserRole.Administrator, UserRole.Administrator.ToDisplayName(), "Pode tudo, inclusive cadastrar usuários e mudar as configurações."),
    ];

    public override string Title => _user.Id == 0 ? "Novo usuário" : $"Editar {_user.Name}";

    public bool IsNew => _user.Id == 0;

    public bool IsSelf { get; }

    public bool CanChangeAccess => !IsSelf;

    public string PasswordLabel => IsNew ? "Senha" : "Senha nova";

    public string PasswordHint => IsNew
        ? "Pelo menos 6 caracteres. Combine com a pessoa e peça que ela troque depois, no menu do usuário."
        : "Deixe em branco para manter a senha atual. Gravar também libera quem errou a senha muitas vezes.";

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial string Login { get; set; }

    [ObservableProperty]
    public partial Choice<UserRole> Role { get; set; }

    [ObservableProperty]
    public partial bool IsUserActive { get; set; }

    [ObservableProperty]
    public partial string Password { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Confirmation { get; set; } = string.Empty;

    protected override async Task<OperationResult<UserAccount>> SubmitAsync()
    {
        var edited = _user.Clone();
        edited.Name = Name;
        edited.Login = Login;
        edited.Role = Role.Value;
        edited.IsActive = IsUserActive;
        var result = await _users.SaveAsync(edited, Password, Confirmation);
        if (!result.Succeeded)
        {
            Password = string.Empty;
            Confirmation = string.Empty;
        }

        return result;
    }
}
