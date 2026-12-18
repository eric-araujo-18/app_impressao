using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.Controls;
using StockManager.Desktop.ViewModels.Dialogs;

namespace StockManager.Desktop.ViewModels;

/// <summary>Usuário na lista, com a situação calculada no momento da leitura.</summary>
/// <param name="User">Conta, sem os resumos de senha.</param>
/// <param name="IsSelf">Verdadeiro para quem está usando o aplicativo.</param>
/// <param name="Now">Momento da leitura, para saber se o bloqueio por senhas erradas ainda vale.</param>
public sealed record UserRow(UserAccount User, bool IsSelf, DateTime Now)
{
    public string Name => IsSelf ? $"{User.Name} (você)" : User.Name;

    public string Login => User.Login;

    public string Role => User.Role.ToDisplayName();

    public bool IsLocked => User.IsActive && User.LockedUntilUtc > Now;

    public string LastSignIn => User.LastSignInAtUtc is { } date
        ? DateTime.SpecifyKind(date, DateTimeKind.Utc).ToLocalTime().ToString("dd/MM/yyyy HH:mm", MeasurementText.Culture)
        : "Nunca entrou";

    public string Status => (User.IsActive, IsLocked) switch
    {
        (false, _) => "Desativado",
        (_, true) => "Esperando: senhas erradas",
        _ => "Ativo",
    };

    public BadgeTone Tone => (User.IsActive, IsLocked) switch
    {
        (false, _) => BadgeTone.Neutral,
        (_, true) => BadgeTone.Warning,
        _ => BadgeTone.Success,
    };

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"{Name}, {Role}, {Status}";
}

/// <summary>Uma permissão que pode ser liberada para os funcionários.</summary>
public sealed partial class PermissionOption(AccessRight right, bool isGranted) : ObservableObject
{
    public AccessRight Right => right;

    public string Name => right.ToDisplayName();

    public string Description => right.Describe();

    [ObservableProperty]
    public partial bool IsGranted { get; set; } = isGranted;

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => Name;
}

/// <summary>Quem pode usar o StockManager e o que os funcionários podem fazer sem pedir autorização. Só para administradores.</summary>
public sealed partial class UsersViewModel : ListPageViewModel<UserRow>
{
    /// <summary>Opções de bloqueio da janela parada, em minutos; zero desliga.</summary>
    public static IReadOnlyList<Choice<int>> LockChoices { get; } =
    [
        new(0, "Nunca"),
        new(5, "Depois de 5 minutos sem uso"),
        new(10, "Depois de 10 minutos sem uso"),
        new(15, "Depois de 15 minutos sem uso"),
        new(30, "Depois de 30 minutos sem uso"),
        new(60, "Depois de 1 hora sem uso"),
        new(120, "Depois de 2 horas sem uso"),
    ];

    private readonly IUserService _users;
    private readonly AccessControl _access;
    private readonly ISettingsService _settings;
    private readonly TimeProvider _clock;
    private bool _isLoadingOptions;

    public UsersViewModel(IUserService users, AccessControl access, ISettingsService settings, TimeProvider clock, PageServices services)
        : base(services, new ListNoun("usuário", "usuários"), int.MaxValue)
    {
        _users = users;
        _access = access;
        _settings = settings;
        _clock = clock;
        LoadOptions();
    }

    /// <summary>O que pode ser liberado para os funcionários; as ações exclusivas dos administradores não aparecem.</summary>
    public ObservableCollection<PermissionOption> Permissions { get; } = [];

    public static string AdministratorOnly => "Somente administradores: "
        + string.Join(", ", Enum.GetValues<AccessRight>().Where(right => right.IsAdministratorOnly()).Select(right => right.ToDisplayName().ToLowerInvariant()))
        + ".";

    [ObservableProperty]
    public partial Choice<int> LockAfter { get; set; } = LockChoices[0];

    /// <summary>Há mudanças nas permissões ou no bloqueio ainda não gravadas.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveOptionsCommand))]
    public partial bool HasOptionChanges { get; private set; }

    public string ToggleActiveText => Selected?.User is { IsActive: false } ? "Ativar" : "Desativar";

    protected override IReadOnlyList<IRelayCommand> SelectionCommands => [EditCommand, ToggleActiveCommand, UnlockCommand];

    private bool CanUnlock => Selected?.IsLocked == true;

    public override bool HandleShortcut(Key key, ModifierKeys modifiers) =>
        key == Key.N && modifiers == ModifierKeys.Control ? Run(AddCommand) : base.HandleShortcut(key, modifiers);

    public override void Abandon() => LoadOptions();

    protected override object GetKey(UserRow item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.User.Id;
    }

    protected override async Task<PagedResult<UserRow>> FetchAsync(PageRequest page)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var text = SearchText.Trim();
        var rows = (await _users.GetAllAsync())
            .Where(user => text.Length == 0
                || user.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase)
                || user.Login.Contains(text, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(user => user.IsActive)
            .ThenBy(user => user.Role)
            .ThenBy(user => user.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(user => new UserRow(user, user.Id == _access.User?.Id, now))
            .ToList();
        return new PagedResult<UserRow>(rows, rows.Count);
    }

    /// <summary>As opções gravadas voltam a aparecer, a não ser que o usuário esteja no meio de uma mudança.</summary>
    protected override Task OnLoadedAsync()
    {
        if (!HasOptionChanges)
        {
            LoadOptions();
        }

        return Task.CompletedTask;
    }

    protected override void OnSelectionUpdated()
    {
        OnPropertyChanged(nameof(ToggleActiveText));
        UnlockCommand.NotifyCanExecuteChanged();
    }

    partial void OnLockAfterChanged(Choice<int> value) => NoteOptionChange();

    private void LoadOptions()
    {
        _isLoadingOptions = true;
        try
        {
            var store = _settings.Current.Store;
            foreach (var option in Permissions)
            {
                option.PropertyChanged -= OnPermissionChanged;
            }

            Permissions.Clear();
            foreach (var right in AccessRules.Grantable)
            {
                var option = new PermissionOption(right, store.EmployeePermissions.Contains(right));
                option.PropertyChanged += OnPermissionChanged;
                Permissions.Add(option);
            }

            LockAfter = LockChoices.FirstOrDefault(choice => choice.Value == store.LockAfterMinutes)
                ?? new Choice<int>(store.LockAfterMinutes, $"Depois de {store.LockAfterMinutes} minutos sem uso");
            HasOptionChanges = false;
        }
        finally
        {
            _isLoadingOptions = false;
        }
    }

    private void OnPermissionChanged(object? sender, PropertyChangedEventArgs e) => NoteOptionChange();

    private void NoteOptionChange() => HasOptionChanges |= !_isLoadingOptions;

    [RelayCommand]
    private Task AddAsync() => EditUserAsync(new UserAccount());

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private Task EditAsync() => EditUserAsync(Selected!.User);

    [RelayCommand(CanExecute = nameof(HasOneSelected))]
    private async Task ToggleActiveAsync()
    {
        var user = Selected!.User.Clone();
        if (user.IsActive && !await Services.Dialogs.ConfirmAsync(
            $"Desativar {user.Name}?",
            "A pessoa deixa de conseguir entrar e de autorizar ações. O que ela já registrou continua no histórico, com o nome dela.",
            "Desativar",
            isDestructive: true))
        {
            return;
        }

        user.IsActive = !user.IsActive;
        var result = await _users.SaveAsync(user);
        if (result.Succeeded)
        {
            Services.Notifications.ShowSuccess(user.IsActive ? $"{user.Name} pode entrar de novo." : $"{user.Name} foi desativado.");
            Services.Store.NotifyChanged();
        }
        else
        {
            Services.Notifications.ShowError(result.ErrorMessage);
        }
    }

    /// <summary>Libera quem errou a senha muitas vezes seguidas, sem esperar.</summary>
    [RelayCommand(CanExecute = nameof(CanUnlock))]
    private async Task UnlockAsync()
    {
        var user = Selected!.User;
        var result = await _users.SaveAsync(user.Clone());
        if (result.Succeeded)
        {
            Services.Notifications.ShowSuccess($"{user.Name} já pode tentar entrar de novo.");
            Services.Store.NotifyChanged();
        }
        else
        {
            Services.Notifications.ShowError(result.ErrorMessage);
        }
    }

    [RelayCommand(CanExecute = nameof(HasOptionChanges))]
    private async Task SaveOptionsAsync()
    {
        var granted = Permissions.Where(option => option.IsGranted).Select(option => option.Right).ToList();
        var result = await _users.SetEmployeePermissionsAsync(granted);
        if (result.Succeeded)
        {
            result = await _users.SetLockAfterMinutesAsync(LockAfter.Value);
        }

        if (!result.Succeeded)
        {
            Services.Notifications.ShowError(result.ErrorMessage);
            return;
        }

        LoadOptions();
        Services.Notifications.ShowSuccess("Permissões dos funcionários gravadas. Valem a partir da próxima ação de cada um.");
    }

    [RelayCommand]
    private void DiscardOptions() => LoadOptions();

    private async Task EditUserAsync(UserAccount user)
    {
        var isSelf = user.Id != 0 && user.Id == _access.User?.Id;
        var dialog = new UserDialogViewModel(user, isSelf, _users, Services.Dialogs);
        if (await Services.Dialogs.ShowAsync(dialog) is { } saved)
        {
            Services.Notifications.ShowSuccess(user.Id == 0
                ? $"{saved.Name} foi cadastrado. Para entrar, use o usuário {saved.Login} e a senha que você definiu."
                : $"{saved.Name} foi atualizado.");
            Services.Store.NotifyChanged();
        }
    }
}
