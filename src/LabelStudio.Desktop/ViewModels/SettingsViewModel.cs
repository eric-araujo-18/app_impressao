using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Application.Services;
using LabelStudio.Desktop.Controls;
using LabelStudio.Desktop.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.ViewModels;

/// <summary>Tamanho guardado pelo usuário, como aparece na lista.</summary>
public sealed record CustomSizeItem(CustomLabelSize Size, string Title)
{
    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => Title;
}

/// <summary>Configurações do aplicativo. Cada alteração é gravada na hora.</summary>
public sealed partial class SettingsViewModel : PageViewModel
{
    private static readonly FileFilter BackupFilter = new("Cópia de segurança", IDatabaseMaintenance.BackupExtension);

    private readonly ISettingsService _settings;
    private readonly IDataLocation _location;
    private readonly IBackupService _backups;
    private readonly DraftKeeper _drafts;
    private readonly AppLifetime _lifetime;
    private readonly NavigationService _navigation;
    private readonly DialogService _dialogs;
    private readonly IFilePicker _files;
    private readonly NotificationService _notifications;
    private readonly ErrorReporter _errors;
    private readonly AccessGuard _guard;
    private readonly AccessControl _access;

    public SettingsViewModel(
        ISettingsService settings,
        IDataLocation location,
        IBackupService backups,
        IFontCatalog fonts,
        PrinterSelection printers,
        DraftKeeper drafts,
        AppLifetime lifetime,
        NavigationService navigation,
        DialogService dialogs,
        IFilePicker files,
        NotificationService notifications,
        ErrorReporter errors,
        AccessGuard guard,
        AccessControl access)
    {
        _guard = guard;
        _access = access;
        _settings = settings;
        _location = location;
        _backups = backups;
        _drafts = drafts;
        _lifetime = lifetime;
        _navigation = navigation;
        _dialogs = dialogs;
        _files = files;
        _notifications = notifications;
        _errors = errors;
        Fonts = fonts.Families;
        Printers = printers;
        settings.Changed += (_, _) => OnPropertyChanged(string.Empty);
        printers.Changed += (_, _) => OnPropertyChanged(nameof(PrinterSummary));
    }

    /// <summary>Impressora padrão; a mesma seleção aparece no editor.</summary>
    public PrinterSelection Printers { get; }

    /// <summary>Resolução e calibração da impressora padrão, que são ajustadas na tela de impressoras.</summary>
    public string PrinterSummary
    {
        get
        {
            if (Printers.Current is not { } printer)
            {
                return "Adicione uma impressora para ajustar.";
            }

            var offset = printer.OffsetXMm == 0 && printer.OffsetYMm == 0
                ? "sem correção de posição"
                : $"correção de {MeasurementText.Mm(printer.OffsetXMm)} na horizontal e {MeasurementText.Mm(printer.OffsetYMm)} na vertical";
            return $"{Printers.Resolution}, {offset}.";
        }
    }

    public IReadOnlyList<string> Fonts { get; }

    // Aparência

    public AppTheme Theme
    {
        get => _settings.Current.Theme;
        set => Update(settings => settings with { Theme = value });
    }

    public LengthUnit Unit
    {
        get => _settings.Current.Unit;
        set => Update(settings => settings with { Unit = value });
    }

    // Etiquetas novas

    public double? DefaultWidth
    {
        get => _settings.Current.DefaultLabelSize.Width;
        set => UpdateNumber(value, (settings, width) => settings with { DefaultLabelSize = settings.DefaultLabelSize with { Width = width } });
    }

    public double? DefaultHeight
    {
        get => _settings.Current.DefaultLabelSize.Height;
        set => UpdateNumber(value, (settings, height) => settings with { DefaultLabelSize = settings.DefaultLabelSize with { Height = height } });
    }

    public double? DefaultMargin
    {
        get => _settings.Current.DefaultMarginMm;
        set => UpdateNumber(value, (settings, margin) => settings with { DefaultMarginMm = margin });
    }

    public double? DefaultSpacing
    {
        get => _settings.Current.DefaultSpacingMm;
        set => UpdateNumber(value, (settings, spacing) => settings with { DefaultSpacingMm = spacing });
    }

    public string DefaultFont
    {
        get => _settings.Current.DefaultFontFamily;
        set
        {
            if (!string.IsNullOrEmpty(value))
            {
                Update(settings => settings with { DefaultFontFamily = value });
            }
        }
    }

    public string StoreName
    {
        get => _settings.Current.DefaultStoreName;
        set => Update(settings => settings with { DefaultStoreName = value });
    }

    public static int StoreNameMaxLength => Product.NameMaxLength;

    /// <summary>Com usuários cadastrados, o nome da loja é um dado da loja e só um administrador o altera, no StockManager.</summary>
    public bool IsStoreNameLocked => _access.IsEnforced;

    public string StoreNameHint => IsStoreNameLocked
        ? "Já vem preenchido nas etiquetas novas. Só um administrador o altera, no StockManager."
        : "Já vem preenchido nas etiquetas novas.";

    public IReadOnlyList<CustomSizeItem> CustomSizes =>
    [
        .. _settings.Current.CustomSizes.Select(size => new CustomSizeItem(
            size,
            $"{LengthUnits.FormatSize(size.Size.Width, size.Size.Height, Unit)} · {(size.Columns == 1 ? "1 coluna" : $"{size.Columns} colunas")}")),
    ];

    // Preferências

    public bool ReviewBeforePrinting
    {
        get => _settings.Current.ReviewBeforePrinting;
        set => Update(settings => settings with { ReviewBeforePrinting = value });
    }

    public bool SnapToGuides
    {
        get => _settings.Current.SnapToGuides;
        set => Update(settings => settings with { SnapToGuides = value });
    }

    public bool ShowGrid
    {
        get => _settings.Current.ShowGrid;
        set => Update(settings => settings with { ShowGrid = value });
    }

    public bool RestoreDraft
    {
        get => _settings.Current.RestoreDraft;
        set => Update(settings => settings with { RestoreDraft = value });
    }

    // Dados

    public string DataDirectory => _location.DataDirectory;

    public bool IsCustomDirectory => !string.Equals(_location.DataDirectory, _location.DefaultDirectory, StringComparison.OrdinalIgnoreCase);

    public static string Version =>
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? string.Empty;

    [RelayCommand]
    private Task RemoveSizeAsync(CustomSizeItem item) =>
        _settings.UpdateAsync(settings => settings with { CustomSizes = [.. settings.CustomSizes.Where(size => size != item.Size)] });

    [RelayCommand]
    private void OpenPrinters() => _navigation.GoTo(AppPage.Printers);

    [RelayCommand]
    private void OpenDataFolder() => AppLifetime.OpenPath(_location.DataDirectory);

    [RelayCommand]
    private void OpenLogs()
    {
        Directory.CreateDirectory(_location.LogsDirectory);
        AppLifetime.OpenPath(_location.LogsDirectory);
    }

    [RelayCommand]
    private async Task ChangeFolderAsync() => await _guard.RunAsync(AccessRight.RestoreData, "mudar a pasta de dados", async () =>
    {
        if (_files.PickFolder("Escolher a pasta de dados", _location.DataDirectory) is { } folder)
        {
            await MoveToAsync(folder);
        }
    });

    [RelayCommand]
    private async Task UseDefaultFolderAsync() =>
        await _guard.RunAsync(AccessRight.RestoreData, "mudar a pasta de dados", () => MoveToAsync(_location.DefaultDirectory));

    [RelayCommand]
    private async Task BackUpAsync() => await _guard.RunAsync(AccessRight.MakeBackups, "fazer cópias de segurança", SaveBackupAsync);

    [RelayCommand]
    private async Task RestoreAsync() => await _guard.RunAsync(AccessRight.RestoreData, "restaurar uma cópia de segurança", PickRestoreAsync);

    /// <summary>Grava e confere a cópia, que entra no histórico de cópias da loja, o mesmo do StockManager.</summary>
    private async Task SaveBackupAsync()
    {
        Directory.CreateDirectory(_location.BackupsDirectory);
        var name = $"LabelStudio {DateTime.Now:yyyy-MM-dd HH-mm}";
        if (_files.PickFileToSave("Salvar cópia de segurança", name, BackupFilter, _location.BackupsDirectory) is not { } file)
        {
            return;
        }

        // A cópia lê o banco inteiro: fora da linha da interface, a janela continua respondendo.
        var result = await Task.Run(() => _backups.CreateAsync(file));
        if (result.Succeeded)
        {
            _notifications.ShowSuccess("Cópia de segurança gravada e conferida.", "Abrir pasta", () => AppLifetime.OpenPath(Path.GetDirectoryName(file)!));
        }
        else
        {
            _notifications.ShowError(result.ErrorMessage);
        }
    }

    /// <summary>A troca só é agendada com o StockManager fechado, porque os dois usam os mesmos dados.</summary>
    private async Task PickRestoreAsync()
    {
        if (_files.PickFileToOpen("Restaurar cópia de segurança", BackupFilter) is not { } file)
        {
            return;
        }

        if (await _backups.CheckRestoreAsync(file) is { Succeeded: false } refused)
        {
            _notifications.ShowError(refused.ErrorMessage);
            return;
        }

        if (!await _dialogs.ConfirmAsync(
            "Restaurar a cópia de segurança?",
            "Produtos, modelos, impressoras, histórico e configurações atuais serão substituídos pelos da cópia, também no StockManager. "
                + "O LabelStudio será reiniciado. Antes da troca, os dados atuais são guardados na pasta \"Cópias de segurança\".",
            "Restaurar e reiniciar",
            isDestructive: true))
        {
            return;
        }

        var result = await _backups.ScheduleRestoreAsync(file);
        if (result.Succeeded)
        {
            _lifetime.Restart();
        }
        else
        {
            _notifications.ShowError(result.ErrorMessage);
        }
    }

    private async Task MoveToAsync(string folder)
    {
        var explanation = _location.ContainsData(folder)
            ? "Esta pasta já tem dados do LabelStudio, que passarão a ser usados no lugar dos atuais."
            : "Os dados atuais serão copiados para esta pasta, que passará a ser usada.";
        if (await _dialogs.ConfirmAsync(
            "Mudar a pasta de dados?",
            $"{folder}\n\n{explanation} Os arquivos da pasta atual não são apagados. O LabelStudio será reiniciado.",
            "Mudar e reiniciar"))
        {
            await _drafts.SaveAsync();
            await _location.MoveToAsync(folder);
            _lifetime.Restart();
        }
    }

    private void UpdateNumber(double? value, Func<AppSettings, double, AppSettings> change)
    {
        if (value is { } number)
        {
            Update(settings => change(settings, number));
        }
    }

    private async void Update(Func<AppSettings, AppSettings> change)
    {
        try
        {
            await _settings.UpdateAsync(change);
        }
        catch (Exception exception)
        {
            _errors.Report(exception, "Falha ao gravar as configurações.");
        }
    }
}
