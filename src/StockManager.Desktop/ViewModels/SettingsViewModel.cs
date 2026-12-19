using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reflection;
using System.Windows.Input;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using StockManager.Desktop.Services;

namespace StockManager.Desktop.ViewModels;

/// <summary>Forma de pagamento, aceita ou não pela loja.</summary>
public sealed partial class PaymentMethodOption(PaymentMethod method, bool isAccepted) : ObservableObject
{
    public PaymentMethod Method => method;

    public string Name => method.ToDisplayName();

    [ObservableProperty]
    public partial bool IsAccepted { get; set; } = isAccepted;

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => Name;
}

/// <summary>
/// Dados e regras da loja, logotipo, aparência e pasta de dados. Só os administradores veem esta tela. Dados e regras são gravados
/// juntos, ao salvar; logotipo, tema e pasta valem na hora.
/// </summary>
public sealed partial class SettingsViewModel : StorePageViewModel
{
    /// <summary>Campos gravados pelo botão Salvar; mudar qualquer um deles deixa alterações pendentes.</summary>
    private static readonly HashSet<string> FormFields =
    [
        nameof(StoreName), nameof(TradeName), nameof(Document), nameof(Phone), nameof(WhatsApp), nameof(Address),
        nameof(MaxDiscountPercent), nameof(RequiresOpenCashRegister), nameof(AllowsNegativeStock), nameof(GeneratesBarcodes), nameof(UsesCategories),
        nameof(ReceiptPaper), nameof(ReceiptMessage),
    ];

    private readonly IStoreSettingsService _store;
    private readonly ISettingsService _settings;
    private readonly IDataLocation _location;
    private readonly AppLifetime _lifetime;
    private bool _isLoading;

    public SettingsViewModel(
        IStoreSettingsService store, ISettingsService settings, IDataLocation location, AppLifetime lifetime, PageServices services)
        : base(services)
    {
        _store = store;
        _settings = settings;
        _location = location;
        _lifetime = lifetime;
        foreach (var method in Enum.GetValues<PaymentMethod>())
        {
            var option = new PaymentMethodOption(method, isAccepted: false);
            option.PropertyChanged += (_, _) => NoteChange();
            PaymentMethods.Add(option);
        }

        settings.Changed += (_, _) => OnPropertyChanged(nameof(Theme));
        LoadForm();
    }

    // Loja

    [ObservableProperty]
    public partial string StoreName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string TradeName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Document { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Phone { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string WhatsApp { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Address { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ImageSource? Logo { get; private set; }

    [ObservableProperty]
    public partial string LogoError { get; private set; } = string.Empty;

    // Vendas e estoque

    [ObservableProperty]
    public partial decimal? MaxDiscountPercent { get; set; }

    public ObservableCollection<PaymentMethodOption> PaymentMethods { get; } = [];

    [ObservableProperty]
    public partial bool AllowsNegativeStock { get; set; }

    [ObservableProperty]
    public partial bool RequiresOpenCashRegister { get; set; }

    [ObservableProperty]
    public partial bool GeneratesBarcodes { get; set; }

    [ObservableProperty]
    public partial bool UsesCategories { get; set; }

    // Comprovante

    [ObservableProperty]
    public partial ReceiptPaper ReceiptPaper { get; set; }

    [ObservableProperty]
    public partial string ReceiptMessage { get; set; } = string.Empty;

    /// <summary>Problemas que impediram a gravação.</summary>
    public ObservableCollection<ValidationIssue> Issues { get; } = [];

    /// <summary>Há mudanças nos dados ou nas regras ainda não gravadas.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(DiscardCommand))]
    public partial bool HasChanges { get; private set; }

    // Aparência e dados

    /// <summary>Vale na hora, também para o LabelStudio.</summary>
    public AppTheme Theme
    {
        get => _settings.Current.Theme;
        set => UpdateTheme(value);
    }

    public string DataDirectory => _location.DataDirectory;

    public bool IsCustomDirectory => !string.Equals(_location.DataDirectory, _location.DefaultDirectory, StringComparison.OrdinalIgnoreCase);

    public static string Version =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? string.Empty;

    public override bool HandleShortcut(Key key, ModifierKeys modifiers) =>
        key == Key.S && modifiers == ModifierKeys.Control ? Run(SaveCommand) : base.HandleShortcut(key, modifiers);

    public override void Abandon() => LoadForm();

    /// <summary>O que está gravado volta a aparecer, a não ser que o usuário esteja no meio de uma mudança.</summary>
    protected override async Task LoadAsync()
    {
        if (!HasChanges)
        {
            LoadForm();
        }

        Logo = PictureFile.Load(await _store.GetLogoAsync());
        OnPropertyChanged(nameof(Theme));
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPropertyChanged(e);
        if (e.PropertyName is { } name && FormFields.Contains(name))
        {
            NoteChange();
        }
    }

    [RelayCommand(CanExecute = nameof(HasChanges))]
    private async Task SaveAsync()
    {
        Issues.Clear();
        if (MaxDiscountPercent is not { } discount)
        {
            Issues.Add(ValidationIssue.Error("store.discount.required", "Informe o limite de desconto. Com 0%, todo desconto pede autorização."));
            return;
        }

        var result = await _store.SaveAsync(new StoreOptions
        {
            Profile = new StoreProfile
            {
                Name = StoreName,
                TradeName = TradeName,
                Document = Document,
                Phone = Phone,
                WhatsApp = WhatsApp,
                Address = Address,
            },
            MaxDiscountPercent = discount,
            PaymentMethods = [.. PaymentMethods.Where(option => option.IsAccepted).Select(option => option.Method)],
            AllowsNegativeStock = AllowsNegativeStock,
            RequiresOpenCashRegister = RequiresOpenCashRegister,
            GeneratesBarcodes = GeneratesBarcodes,
            UsesCategories = UsesCategories,
            ReceiptPaper = ReceiptPaper,
            ReceiptMessage = ReceiptMessage,
        });
        if (!result.Succeeded)
        {
            foreach (var issue in result.Issues)
            {
                Issues.Add(issue);
            }

            return;
        }

        LoadForm();
        Services.Notifications.ShowSuccess("Configurações gravadas. Valem a partir de agora para todos os usuários.");
    }

    [RelayCommand(CanExecute = nameof(HasChanges))]
    private void Discard() => LoadForm();

    [RelayCommand]
    private async Task ChooseLogoAsync()
    {
        if (Services.Files.PickFileToOpen("Escolher o logotipo", PictureFile.Filter) is not { } file)
        {
            return;
        }

        if (PictureFile.Read(file) is not { } content)
        {
            LogoError = "Este arquivo não pôde ser lido como imagem.";
            return;
        }

        var result = await _store.SetLogoAsync(content);
        LogoError = result.ErrorMessage;
        if (result.Succeeded)
        {
            Logo = PictureFile.Load(content);
            Services.Notifications.ShowSuccess("Logotipo gravado.");
        }
    }

    [RelayCommand]
    private async Task RemoveLogoAsync()
    {
        if (!await Services.Dialogs.ConfirmAsync(
            "Retirar o logotipo?",
            "A imagem deixa de sair nos relatórios. Para usá-la de novo, escolha o arquivo outra vez.",
            "Retirar",
            isDestructive: true))
        {
            return;
        }

        var result = await _store.SetLogoAsync(null);
        LogoError = result.ErrorMessage;
        if (result.Succeeded)
        {
            Logo = null;
            Services.Notifications.ShowSuccess("Logotipo retirado.");
        }
    }

    [RelayCommand]
    private void OpenDataFolder() => AppLifetime.OpenPath(_location.DataDirectory);

    [RelayCommand]
    private void OpenLogs()
    {
        Directory.CreateDirectory(_location.LogsDirectory);
        AppLifetime.OpenPath(_location.LogsDirectory);
    }

    [RelayCommand]
    private async Task ChangeFolderAsync() => await Services.Guard.RunAsync(AccessRight.RestoreData, "mudar a pasta de dados", async () =>
    {
        if (Services.Files.PickFolder("Escolher a pasta de dados", _location.DataDirectory) is { } folder)
        {
            await MoveToAsync(folder);
        }
    });

    [RelayCommand]
    private async Task UseDefaultFolderAsync() =>
        await Services.Guard.RunAsync(AccessRight.RestoreData, "mudar a pasta de dados", () => MoveToAsync(_location.DefaultDirectory));

    private async Task MoveToAsync(string folder)
    {
        var explanation = _location.ContainsData(folder)
            ? "Esta pasta já tem dados da loja, que passarão a ser usados no lugar dos atuais."
            : "Os dados atuais serão copiados para esta pasta, que passará a ser usada.";
        if (!await Services.Dialogs.ConfirmAsync(
            "Mudar a pasta de dados?",
            $"{folder}\n\n{explanation} Os arquivos da pasta atual não são apagados. O LabelStudio também passa a usar a pasta nova. "
                + "O StockManager será reiniciado.",
            "Mudar e reiniciar"))
        {
            return;
        }

        var result = await _store.MoveDataAsync(folder);
        if (result.Succeeded)
        {
            _lifetime.Restart();
        }
        else
        {
            Services.Notifications.ShowError(result.ErrorMessage);
        }
    }

    private void LoadForm()
    {
        _isLoading = true;
        try
        {
            var current = _settings.Current;
            var store = current.Store;
            StoreName = current.DefaultStoreName;
            TradeName = store.TradeName;
            Document = TaxDocument.Format(store.Document);
            Phone = BrazilianFormat.Phone(store.Phone);
            WhatsApp = BrazilianFormat.Phone(store.WhatsApp);
            Address = store.Address;
            MaxDiscountPercent = store.MaxDiscountPercent;
            AllowsNegativeStock = store.AllowsNegativeStock;
            RequiresOpenCashRegister = store.RequiresOpenCashRegister;
            GeneratesBarcodes = store.GeneratesBarcodes;
            UsesCategories = store.UsesCategories;
            ReceiptPaper = store.ReceiptPaper;
            ReceiptMessage = store.ReceiptMessage;
            foreach (var option in PaymentMethods)
            {
                option.IsAccepted = store.PaymentMethods.Contains(option.Method);
            }

            Issues.Clear();
            HasChanges = false;
        }
        finally
        {
            _isLoading = false;
        }
    }

    private void NoteChange() => HasChanges |= !_isLoading;

    private async void UpdateTheme(AppTheme theme)
    {
        try
        {
            await _settings.UpdateAsync(settings => settings with { Theme = theme });
        }
        catch (Exception exception)
        {
            Services.Errors.Report(exception, "Falha ao gravar o tema.");
        }
    }
}
