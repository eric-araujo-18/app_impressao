using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Editing;
using LabelStudio.Application.Interfaces.Printing;
using LabelStudio.Application.Services;
using LabelStudio.Desktop.Services;
using LabelStudio.Desktop.ViewModels.Dialogs;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.ViewModels;

/// <summary>Impressora na lista da tela.</summary>
public sealed partial class PrinterListItem(int id) : ObservableObject
{
    public int Id => id;

    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Connection { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsDefault { get; set; }

    [ObservableProperty]
    public partial bool IsSimulation { get; set; }

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"{Name}. {Connection}";
}

/// <summary>Impressoras configuradas, ajustes, calibração e recursos do equipamento.</summary>
public sealed partial class PrintersViewModel : PageViewModel
{
    private readonly IPrinterConfigurationService _configurations;
    private readonly IPrinterModelCatalog _catalog;
    private readonly IPrinterDiscovery _discovery;
    private readonly IPrinterService _printerService;
    private readonly PrintCoordinator _coordinator;
    private readonly LabelEditingSession _session;
    private readonly DialogService _dialogs;
    private readonly NotificationService _notifications;
    private readonly ErrorReporter _errors;
    private IReadOnlyList<PrinterConfiguration> _printers = [];

    public PrintersViewModel(
        IPrinterConfigurationService configurations,
        IPrinterModelCatalog catalog,
        IPrinterDiscovery discovery,
        IPrinterService printerService,
        PrintCoordinator coordinator,
        LabelEditingSession session,
        DialogService dialogs,
        NotificationService notifications,
        ErrorReporter errors)
    {
        _configurations = configurations;
        _catalog = catalog;
        _discovery = discovery;
        _printerService = printerService;
        _coordinator = coordinator;
        _session = session;
        _dialogs = dialogs;
        _notifications = notifications;
        _errors = errors;
        configurations.Changed += async (_, _) => await LoadAsync();
    }

    public ObservableCollection<PrinterListItem> Items { get; } = [];

    [ObservableProperty]
    public partial PrinterListItem? Selected { get; set; }

    /// <summary>Configuração da impressora selecionada.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGuide))]
    public partial PrinterEditorViewModel? Editor { get; private set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    public bool HasGuide => Editor is not null && _catalog.Get(Editor.Profile.Id).Guide is not null;

    // Recursos do equipamento

    [ObservableProperty]
    public partial double? TestWidth { get; set; }

    [ObservableProperty]
    public partial double? TestHeight { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FeedCommand), nameof(CalibrateSensorCommand), nameof(QueryStatusCommand))]
    public partial bool IsBusy { get; private set; }

    /// <summary>Resultado do último recurso usado.</summary>
    [ObservableProperty]
    public partial string UtilityMessage { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsUtilityProblem { get; private set; }

    private SizeMm TestSize => new(TestWidth ?? 50, TestHeight ?? 30);

    public override async Task ActivateAsync()
    {
        TestWidth ??= _session.Document.LabelSize.Width;
        TestHeight ??= _session.Document.LabelSize.Height;
        await LoadAsync();
    }

    partial void OnSelectedChanged(PrinterListItem? value)
    {
        var printer = _printers.FirstOrDefault(candidate => candidate.Id == value?.Id);
        if (Editor is not null && printer?.Id == Editor.Printer.Id)
        {
            return;
        }

        _ = Editor?.FlushAsync();
        UtilityMessage = string.Empty;
        Editor = printer is null ? null : new PrinterEditorViewModel(printer, _configurations, _catalog, _discovery, _errors);
    }

    [RelayCommand]
    private async Task AddAsync()
    {
        if (await _dialogs.ShowAsync(new AddPrinterDialogViewModel(_configurations, _catalog, _discovery, _printers)) is { } added)
        {
            await LoadAsync();
            Selected = Items.FirstOrDefault(item => item.Id == added.Id);
            _notifications.ShowSuccess($"{added.Name} foi adicionada.");
        }
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (Selected is not { } selected)
        {
            return;
        }

        if (await _dialogs.ConfirmAsync(
            "Remover a impressora?",
            $"A configuração e a calibração de \"{selected.Name}\" serão excluídas do LabelStudio. Esta ação não pode ser desfeita. Nada muda nas impressoras instaladas no Windows.",
            "Remover",
            isDestructive: true))
        {
            await _configurations.DeleteAsync(selected.Id);
        }
    }

    [RelayCommand]
    private Task MakeDefaultAsync() => Selected is { } selected ? _configurations.SetDefaultAsync(selected.Id) : Task.CompletedTask;

    [RelayCommand]
    private async Task PrintTestAsync()
    {
        if (await GetReadyPrinterAsync() is { } printer)
        {
            await _coordinator.ReviewTestLabelAsync(printer, TestSize);
        }
    }

    [RelayCommand]
    private async Task CalibratePositionAsync()
    {
        if (await GetReadyPrinterAsync() is not { } printer || Editor is not { } editor)
        {
            return;
        }

        var dialog = new CalibrationDialogViewModel(
            new CalibrationOffset(printer.OffsetXMm, printer.OffsetYMm),
            TestSize,
            size => _coordinator.ReviewTestLabelAsync(printer, size));
        if (await _dialogs.ShowAsync(dialog) is { } offset)
        {
            editor.OffsetX = offset.XMm;
            editor.OffsetY = offset.YMm;
            await editor.FlushAsync();
            _notifications.ShowSuccess(
                "Calibração gravada. Imprima outra etiqueta de teste para conferir.",
                "Imprimir teste",
                () => PrintTestCommand.Execute(null));
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseEquipment))]
    private Task FeedAsync() => RunAsync(PrinterUtility.FeedLabel);

    [RelayCommand(CanExecute = nameof(CanUseEquipment))]
    private Task CalibrateSensorAsync() => RunAsync(PrinterUtility.CalibrateSensor);

    [RelayCommand(CanExecute = nameof(CanUseEquipment))]
    private Task QueryStatusAsync() => RunAsync(PrinterUtility.QueryStatus);

    private bool CanUseEquipment() => !IsBusy;

    [RelayCommand]
    private Task ShowGuideAsync()
    {
        var model = Editor is null ? null : _catalog.Get(Editor.Profile.Id);
        return model?.Guide is { } guide
            ? _dialogs.ShowAsync(new PrinterGuideDialogViewModel(model.Profile.DisplayName, guide))
            : Task.CompletedTask;
    }

    private async Task RunAsync(PrinterUtility utility)
    {
        if (await GetReadyPrinterAsync() is not { } printer)
        {
            return;
        }

        IsBusy = true;
        UtilityMessage = string.Empty;
        try
        {
            var result = await Task.Run(() => _printerService.RunUtilityAsync(printer, utility));
            IsUtilityProblem = !result.Succeeded || result.Status?.HasProblem == true;
            UtilityMessage = result.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Grava o que estiver pendente, para que o recurso use a configuração que está na tela.</summary>
    private async Task<PrinterConfiguration?> GetReadyPrinterAsync()
    {
        if (Editor is not { } editor)
        {
            return null;
        }

        if (!await editor.FlushAsync())
        {
            _notifications.ShowError(editor.Error);
            return null;
        }

        return editor.Printer.Clone();
    }

    private async Task LoadAsync()
    {
        try
        {
            _printers = await _configurations.GetAllAsync();
        }
        catch (Exception exception)
        {
            _errors.Report(exception, "Falha ao carregar as impressoras.");
            return;
        }

        RefreshItems();
        IsEmpty = Items.Count == 0;
        if (Editor is not null && _printers.FirstOrDefault(printer => printer.Id == Editor.Printer.Id) is { } edited)
        {
            // A impressora padrão também é trocada em outras telas; a cópia em edição precisa acompanhar.
            Editor.Printer.IsDefault = edited.IsDefault;
        }

        if (Selected is null || !Items.Contains(Selected))
        {
            Selected = Items.FirstOrDefault(item => item.IsDefault) ?? Items.FirstOrDefault();
        }
    }

    /// <summary>Atualiza os itens no lugar, para que a seleção e o foco não se percam enquanto o usuário digita.</summary>
    private void RefreshItems()
    {
        for (var index = Items.Count - 1; index >= 0; index--)
        {
            if (_printers.All(printer => printer.Id != Items[index].Id))
            {
                Items.RemoveAt(index);
            }
        }

        foreach (var printer in _printers)
        {
            var item = Items.FirstOrDefault(candidate => candidate.Id == printer.Id);
            if (item is null)
            {
                item = new PrinterListItem(printer.Id);
                Items.Add(item);
            }

            item.Name = printer.Name;
            item.Connection = printer.DescribeConnection();
            item.IsDefault = printer.IsDefault;
            item.IsSimulation = printer.IsSimulation;
        }
    }
}
