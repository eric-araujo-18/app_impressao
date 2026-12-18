using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Enums;
using LabelStudio.Presentation.Services;
using LabelStudio.Presentation.ViewModels.Dialogs;
using Microsoft.Extensions.Logging;

namespace LabelStudio.Presentation.ViewModels;

/// <summary>Item da navegação lateral.</summary>
/// <param name="page">Tela aberta pelo item.</param>
/// <param name="title">Nome da tela.</param>
/// <param name="glyph">Ícone.</param>
/// <param name="shortcut">Número usado com Alt; nulo quando a tela não tem atalho.</param>
/// <param name="required">Permissão sem a qual a tela fica escondida; nula quando todos podem vê-la.</param>
public sealed partial class NavigationItem(Enum page, string title, string glyph, int? shortcut, AccessRight? required = null) : ObservableObject
{
    public Enum Page => page;

    public AccessRight? Required => required;

    public string Title => title;

    public string Glyph => glyph;

    public int? Shortcut => shortcut;

    /// <summary>Atalho mostrado na dica do item.</summary>
    public string Hint => shortcut is { } number ? $"{title} (Alt+{number})" : title;

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    [ObservableProperty]
    public partial bool IsVisible { get; set; } = true;

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => title;
}

/// <summary>Módulo da barra do alto: um botão que reúne uma ou mais telas, mostradas em abas logo abaixo dele.</summary>
/// <param name="title">Nome do módulo.</param>
/// <param name="glyph">Ícone.</param>
/// <param name="shortcut">Número usado com Alt; nulo quando o módulo não tem atalho.</param>
/// <param name="pages">Telas do módulo, na ordem das abas. A primeira é a que abre quando o módulo é escolhido pela primeira vez.</param>
public sealed partial class NavigationModule(string title, string glyph, int? shortcut, IReadOnlyList<NavigationItem> pages) : ObservableObject
{
    public string Title => title;

    public string Glyph => glyph;

    public int? Shortcut => shortcut;

    /// <summary>Atalho mostrado na dica do módulo.</summary>
    public string Hint => shortcut is { } number ? $"{title} (Alt+{number})" : title;

    public IReadOnlyList<NavigationItem> Pages => pages;

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    /// <summary>Falso quando o usuário não pode abrir nenhuma das telas do módulo.</summary>
    [ObservableProperty]
    public partial bool IsVisible { get; set; } = true;

    /// <summary>Verdadeiro com mais de uma tela à vista: as abas aparecem.</summary>
    [ObservableProperty]
    public partial bool HasTabs { get; set; }

    /// <summary>Última tela aberta no módulo, para voltar a ela.</summary>
    internal NavigationItem? LastPage { get; set; }

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => title;

    internal bool Contains(Enum page) => pages.Any(item => item.Page.Equals(page));

    internal void Update()
    {
        var visible = pages.Count(item => item.IsVisible);
        IsVisible = visible > 0;
        HasTabs = visible > 1;
    }
}

/// <summary>Situação da abertura do aplicativo.</summary>
public enum StartupStage
{
    Loading,
    Ready,
    Failed,
}

/// <summary>Serviços que toda janela principal usa.</summary>
public sealed record ShellContext(
    ISettingsService Settings,
    IDataLocation Location,
    StoreEvents Store,
    IDataChangeMonitor Changes,
    NavigationService Navigation,
    DialogService Dialogs,
    NotificationService Notifications,
    AppLifetime Lifetime,
    ThemeService Theme,
    ErrorReporter Errors,
    AccessControl Access,
    IUserService Users,
    TimeProvider Clock,
    ILogger<ShellViewModelBase> Logger);

/// <summary>Janela principal: navegação, abertura dos dados, diálogos e avisos. As telas são definidas por cada aplicativo.</summary>
public abstract partial class ShellViewModelBase : ObservableObject
{
    private readonly ShellContext _context;
    private readonly Dictionary<Enum, PageViewModel> _pages = [];
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private Enum? _currentPage;
    private bool _isRefreshing;
    private DateTimeOffset _lastActivity;
    private UserAccountSnapshot? _lastUser;
    private string _signOutNotice = string.Empty;

    protected ShellViewModelBase(ShellContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        _lastActivity = context.Clock.GetUtcNow();
        context.Navigation.Requested += (_, page) => Navigate(page);
        context.Access.Changed += (_, _) =>
        {
            if (_dispatcher.CheckAccess())
            {
                OnAccessChanged();
            }
            else
            {
                _dispatcher.BeginInvoke(OnAccessChanged);
            }
        };
    }

    /// <summary>Nome do aplicativo, mostrado na janela e nas mensagens.</summary>
    public abstract string AppName { get; }

    public abstract ImageSource AppIcon { get; }

    /// <summary>Telas do aplicativo; a primeira é a inicial.</summary>
    public abstract IReadOnlyList<NavigationItem> Items { get; }

    /// <summary>Módulos da barra do alto, que reúnem as telas. Sem módulos, as telas ficam na barra lateral.</summary>
    public virtual IReadOnlyList<NavigationModule> Modules => [];

    /// <summary>Verdadeiro quando as telas ficam em módulos, na barra do alto.</summary>
    public bool UsesModules => Modules.Count > 0;

    public DialogService Dialogs => _context.Dialogs;

    public NotificationService Notifications => _context.Notifications;

    public AccessControl Access => _context.Access;

    /// <summary>Tela de entrada, quando ela cobre a janela; nula com alguém usando o aplicativo.</summary>
    [ObservableProperty]
    public partial SignInViewModel? Gate { get; private set; }

    [ObservableProperty]
    public partial bool HasUser { get; private set; }

    [ObservableProperty]
    public partial string UserName { get; private set; } = string.Empty;

    /// <summary>Nome e função, para a dica do menu do usuário.</summary>
    [ObservableProperty]
    public partial string UserDescription { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsAdministrator { get; private set; }

    [ObservableProperty]
    public partial bool CanManageUsers { get; private set; }

    [ObservableProperty]
    public partial PageViewModel? CurrentPage { get; private set; }

    /// <summary>Módulo da tela aberta, quando o aplicativo usa módulos.</summary>
    [ObservableProperty]
    public partial NavigationModule? CurrentModule { get; private set; }

    /// <summary>Função de quem está usando, mostrada ao lado do nome.</summary>
    [ObservableProperty]
    public partial string UserRole { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial StartupStage Stage { get; private set; }

    [ObservableProperty]
    public partial string StartupError { get; private set; } = string.Empty;

    /// <summary>Oferece voltar à pasta padrão quando a escolhida pelo usuário não está acessível.</summary>
    [ObservableProperty]
    public partial bool CanUseDefaultFolder { get; private set; }

    [ObservableProperty]
    public partial LengthUnit Unit { get; private set; }

    /// <summary>Abre o banco de dados e mostra a tela inicial.</summary>
    public async Task StartAsync()
    {
        try
        {
            // A montagem do modelo do EF Core leva alguns décimos de segundo: fora da linha da interface a janela não trava.
            var database = await Task.Run(OpenDataAsync);
            ApplySettings();
            _context.Settings.Changed += (_, _) => ApplySettings();
            await PrepareAsync();
            await _context.Changes.HasChangedAsync();
            await Access.IsEnforcedAsync();
            if (RequiresSignIn)
            {
                await ShowGateAsync(string.Empty);
            }

            Stage = StartupStage.Ready;
            OnAccessChanged();
            Navigate(Items.First(item => item.IsVisible).Page);
            Announce(database);
            AnnounceReady();
        }
        catch (Exception exception)
        {
            _context.Logger.LogCritical(exception, "O aplicativo não pôde ser aberto.");
            StartupError = exception is DataStoreException
                ? exception.Message
                : "Não foi possível abrir os dados do aplicativo. Os detalhes foram gravados no registro.";
            CanUseDefaultFolder = _context.Location.IsMissing;
            Stage = StartupStage.Failed;
        }
    }

    /// <summary>Encaminha um atalho de teclado.</summary>
    /// <returns>Verdadeiro quando o atalho foi usado.</returns>
    public bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if (Stage != StartupStage.Ready || Dialogs.Open.Count > 0 || Gate is not null)
        {
            return false;
        }

        if (modifiers == ModifierKeys.Alt && key is >= Key.D0 and <= Key.D9)
        {
            var number = key - Key.D0;
            if (Modules.FirstOrDefault(candidate => candidate.Shortcut == number) is { } module)
            {
                OpenModule(module);
                return true;
            }

            var item = Items.FirstOrDefault(candidate => candidate.Shortcut == number);
            if (item is not null)
            {
                Navigate(item.Page);
            }

            return item is not null;
        }

        if (key == Key.F1 && modifiers == ModifierKeys.None)
        {
            ShowShortcutsCommand.Execute(null);
            return true;
        }

        return HandleAppShortcut(key, modifiers) || CurrentPage?.HandleShortcut(key, modifiers) == true;
    }

    /// <summary>O usuário voltou para a janela: o que outro aplicativo gravou nesse meio-tempo aparece sem precisar recarregar.</summary>
    public async Task OnWindowActivatedAsync()
    {
        if (Stage != StartupStage.Ready || _isRefreshing)
        {
            return;
        }

        _isRefreshing = true;
        try
        {
            if (await _context.Changes.HasChangedAsync())
            {
                await _context.Settings.LoadAsync();
                await Access.IsEnforcedAsync();
                _signOutNotice = "Seu usuário foi desativado por um administrador. Fale com ele ou entre com outro usuário.";
                await Access.RefreshAsync();
                OnAccessChanged();
                _context.Store.NotifyChanged();
            }
        }
        catch (Exception exception)
        {
            _context.Errors.Report(exception, "Falha ao atualizar depois de voltar para a janela.");
        }
        finally
        {
            _signOutNotice = string.Empty;
            _isRefreshing = false;
        }
    }

    /// <summary>O usuário mexeu no teclado ou no mouse.</summary>
    public void NoteActivity() => _lastActivity = _context.Clock.GetUtcNow();

    /// <summary>Chamado pela janela de tempos em tempos: confere o tempo sem uso e faz as tarefas periódicas do aplicativo.</summary>
    public void Tick()
    {
        CheckIdle();
        OnTick();
    }

    /// <summary>Bloqueia a janela depois do tempo sem uso escolhido pela loja.</summary>
    public void CheckIdle()
    {
        var minutes = _context.Settings.Current.Store.LockAfterMinutes;
        if (RequiresSignIn && Stage == StartupStage.Ready && Gate is null && Access.User is not null && minutes > 0
            && _context.Clock.GetUtcNow() - _lastActivity >= TimeSpan.FromMinutes(minutes))
        {
            _ = ShowGateSafelyAsync($"A janela foi bloqueada depois de {minutes} minutos sem uso. Entre de novo para continuar.");
        }
    }

    /// <summary>Outro processo pediu a atenção deste: uma segunda abertura ou um pedido do outro aplicativo.</summary>
    public virtual Task OnCalledAsync() => Task.CompletedTask;

    /// <summary>Carrega o ícone de um dos executáveis.</summary>
    protected static ImageSource LoadIcon(string assembly, string file) =>
        BitmapFrame.Create(new Uri($"pack://application:,,,/{assembly};component/Resources/{file}", UriKind.Absolute));

    /// <summary>Prepara o banco e as preferências. Executado fora da linha da interface.</summary>
    protected abstract Task<DatabaseStartupResult> OpenDataAsync();

    /// <summary>Verdadeiro quando o aplicativo só abre depois de alguém entrar com usuário e senha.</summary>
    protected virtual bool RequiresSignIn => false;

    /// <summary>Diz se quem está usando o aplicativo pode abrir a tela.</summary>
    protected virtual bool CanOpen(Enum page) =>
        Items.FirstOrDefault(item => item.Page.Equals(page))?.Required is not { } right || Access.UserHas(right);

    /// <summary>Abre a administração de usuários, nos aplicativos que a têm.</summary>
    protected virtual void OpenUsers()
    {
    }

    /// <summary>O que cada aplicativo precisa ter pronto antes de mostrar a primeira tela.</summary>
    protected virtual Task PrepareAsync() => Task.CompletedTask;

    /// <summary>Avisos próprios do aplicativo, com a primeira tela já visível.</summary>
    protected virtual void AnnounceReady()
    {
    }

    /// <summary>Tarefas periódicas do aplicativo, como a cópia de segurança automática. Não deve demorar: o trabalho longo vai para outra linha.</summary>
    protected virtual void OnTick()
    {
    }

    protected virtual bool HandleAppShortcut(Key key, ModifierKeys modifiers) => false;

    protected abstract PageViewModel CreatePage(Enum page);

    protected abstract IReadOnlyList<ShortcutGroup> GetShortcuts();

    [RelayCommand]
    private void Navigate(Enum page)
    {
        if (Stage != StartupStage.Ready)
        {
            return;
        }

        if (!CanOpen(page))
        {
            Notifications.ShowInfo("Seu usuário não tem acesso a esta tela. Peça a um administrador.");
            return;
        }

        if (!_pages.TryGetValue(page, out var target))
        {
            target = CreatePage(page);
            _pages.Add(page, target);
        }

        foreach (var item in Items)
        {
            item.IsCurrent = item.Page.Equals(page);
        }

        foreach (var module in Modules)
        {
            module.IsCurrent = module.Contains(page);
            if (module.IsCurrent)
            {
                module.LastPage = module.Pages.First(item => item.Page.Equals(page));
            }
        }

        CurrentModule = Modules.FirstOrDefault(module => module.IsCurrent);

        CurrentPage?.IsActive = false;
        target.IsActive = true;
        CurrentPage = target;
        _currentPage = page;
        _ = ActivateAsync(target);
    }

    /// <summary>Abre o módulo na última tela usada nele, ou na primeira que o usuário pode ver.</summary>
    [RelayCommand]
    private void OpenModule(NavigationModule module)
    {
        ArgumentNullException.ThrowIfNull(module);
        if (Stage != StartupStage.Ready)
        {
            return;
        }

        var target = module.LastPage is { IsVisible: true } last ? last : module.Pages.FirstOrDefault(item => item.IsVisible);
        if (target is null)
        {
            Notifications.ShowInfo("Seu usuário não tem acesso a esta tela. Peça a um administrador.");
            return;
        }

        Navigate(target.Page);
    }

    [RelayCommand]
    private async Task ChangePasswordAsync()
    {
        if (await Dialogs.ShowAsync(new ChangePasswordDialogViewModel(_context.Users)))
        {
            Notifications.ShowSuccess("Senha trocada. Use a nova na próxima vez que entrar.");
        }
    }

    [RelayCommand]
    private async Task CreateRecoveryCodeAsync()
    {
        if (!await Dialogs.ConfirmAsync(
            "Gerar um novo código de recuperação?",
            "O código de recuperação troca a sua senha se você esquecê-la. Ao gerar um novo, o anterior deixa de valer.",
            "Gerar código"))
        {
            return;
        }

        var result = await _context.Users.CreateRecoveryCodeAsync();
        if (result.Succeeded)
        {
            await Dialogs.ShowAsync(new RecoveryCodeDialogViewModel(result.Value!));
        }
        else
        {
            Notifications.ShowError(result.ErrorMessage);
        }
    }

    [RelayCommand]
    private void ManageUsers() => OpenUsers();

    /// <summary>Cobre a janela até alguém entrar; quem estava usando continua conectado e volta de onde parou.</summary>
    [RelayCommand]
    private Task LockAsync() => ShowGateSafelyAsync("Janela bloqueada. Entre de novo para continuar.");

    [RelayCommand]
    private void SignOut()
    {
        AbandonWork();
        _lastUser = null;
        _context.Users.SignOut();
    }

    /// <summary>Atualiza o menu do usuário e as telas visíveis; sem ninguém conectado, volta para a entrada.</summary>
    private void OnAccessChanged()
    {
        var user = Access.User;
        if (user is not null)
        {
            _lastUser = new UserAccountSnapshot(user.Id, user.Login);
        }

        HasUser = user is not null;
        UserName = user?.Name ?? string.Empty;
        UserDescription = user is null ? string.Empty : $"{user.Name} · {user.Role.ToDisplayName()}";
        UserRole = user?.Role.ToDisplayName() ?? string.Empty;
        IsAdministrator = user?.IsAdministrator == true;
        CanManageUsers = user is not null && Access.UserHas(AccessRight.ManageUsers);
        ShowAllowedPages();
        if (Stage != StartupStage.Ready)
        {
            return;
        }

        if (RequiresSignIn && user is null && Gate is null)
        {
            _ = ShowGateSafelyAsync(_signOutNotice);
        }
        else
        {
            LeaveForbiddenPage();
        }
    }

    /// <summary>O menu mostra só as telas que o usuário e as configurações permitem.</summary>
    private void ShowAllowedPages()
    {
        foreach (var item in Items)
        {
            item.IsVisible = CanOpen(item.Page);
        }

        foreach (var module in Modules)
        {
            module.Update();
        }
    }

    /// <summary>Sai da tela aberta quando ela deixou de ser permitida, indo para a primeira que o menu mostra.</summary>
    private void LeaveForbiddenPage()
    {
        if (_currentPage is { } current && !CanOpen(current) && Items.FirstOrDefault(item => item.IsVisible) is { } first)
        {
            Navigate(first.Page);
        }
    }

    /// <summary>Fecha as janelas sem salvar e descarta as alterações pendentes das telas.</summary>
    private void AbandonWork()
    {
        Dialogs.AbandonAll();
        foreach (var page in _pages.Values)
        {
            page.Abandon();
        }
    }

    private async Task ShowGateSafelyAsync(string notice)
    {
        try
        {
            await ShowGateAsync(notice);
        }
        catch (Exception exception)
        {
            _context.Errors.Report(exception, "Falha na tela de entrada.");
        }
    }

    /// <summary>
    /// Mostra a tela de entrada e espera alguém entrar. Se for outra pessoa, as janelas abertas por quem estava antes são fechadas sem
    /// salvar e as alterações pendentes nas telas são descartadas: ninguém continua o trabalho de outro com as permissões dele.
    /// </summary>
    private async Task ShowGateAsync(string notice)
    {
        if (Gate is not null)
        {
            return;
        }

        var previous = Access.User is { } user ? new UserAccountSnapshot(user.Id, user.Login) : _lastUser;
        var gate = new SignInViewModel(_context.Users, AppName, AppIcon, await Access.IsEnforcedAsync(), notice, previous?.Login ?? string.Empty);
        Gate = gate;
        await gate.Completion;
        if (previous is not null && previous.Id != Access.User?.Id)
        {
            AbandonWork();
        }

        Gate = null;
        NoteActivity();
        OnAccessChanged();
    }

    [RelayCommand]
    private async Task ShowShortcutsAsync() => await Dialogs.ShowAsync(new ShortcutsDialogViewModel(GetShortcuts()));

    [RelayCommand]
    private void Retry() => _context.Lifetime.Restart();

    [RelayCommand]
    private void UseDefaultFolder()
    {
        _context.Location.ResetToDefault();
        _context.Lifetime.Restart();
    }

    [RelayCommand]
    private void OpenLogs() => AppLifetime.OpenPath(_context.Location.LogsDirectory);

    private void ApplySettings()
    {
        Unit = _context.Settings.Current.Unit;
        _context.Theme.Apply(_context.Settings.Current.Theme);

        // Uma configuração pode esconder uma tela, como a das categorias no StockManager.
        ShowAllowedPages();
        if (Stage == StartupStage.Ready && Access.User is not null)
        {
            LeaveForbiddenPage();
        }
    }

    private async Task ActivateAsync(PageViewModel page)
    {
        try
        {
            await page.ActivateAsync();
        }
        catch (Exception exception)
        {
            _context.Errors.Report(exception, $"Falha ao abrir a tela {page.GetType().Name}.");
        }
    }

    private void Announce(DatabaseStartupResult database)
    {
        if (database.State == DatabaseStartupState.Recovered)
        {
            _ = Dialogs.AlertAsync(
                "Os dados foram recriados",
                "O arquivo de dados estava danificado e não pôde ser aberto. Ele foi preservado em "
                    + $"{database.PreservedFile} e um novo foi criado. Se você tiver uma cópia de segurança, restaure-a em Configurações.");
        }
        else if (database.State == DatabaseStartupState.RestorePostponed)
        {
            _ = Dialogs.AlertAsync(
                "A restauração ainda não foi feita",
                "Outro programa está usando os dados. Feche o LabelStudio e o StockManager e abra este programa de novo para concluir a "
                    + "restauração. Até lá, continuam valendo os dados atuais.");
        }
    }
}

/// <summary>Quem estava usando o aplicativo, para saber se quem entrou depois é outra pessoa.</summary>
internal sealed record UserAccountSnapshot(int Id, string Login);
