using System.Collections;
using System.Collections.ObjectModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Printing;
using LabelStudio.Application.Services;
using LabelStudio.Desktop.Services;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.ViewModels;

/// <summary>Histórico dos envios, com o que se sabe sobre cada um.</summary>
public sealed partial class HistoryViewModel : PageViewModel
{
    private const int PageSize = 300;

    private readonly IPrintHistoryService _history;
    private readonly PrinterSelection _printers;
    private readonly PrintCoordinator _coordinator;
    private readonly EditorLoader _loader;
    private readonly DialogService _dialogs;
    private readonly NotificationService _notifications;

    public HistoryViewModel(
        IPrintHistoryService history,
        PrinterSelection printers,
        PrintCoordinator coordinator,
        EditorLoader loader,
        DialogService dialogs,
        NotificationService notifications)
    {
        _history = history;
        _printers = printers;
        _coordinator = coordinator;
        _loader = loader;
        _dialogs = dialogs;
        _notifications = notifications;
        history.Changed += async (_, _) => await LoadAsync();
    }

    /// <summary>Pede à tela que leve o foco à pesquisa.</summary>
    public event EventHandler? SearchFocusRequested;

    public ObservableCollection<HistoryItem> Items { get; } = [];

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(Current), nameof(IsSimulation))]
    [NotifyCanExecuteChangedFor(nameof(PrintAgainCommand), nameof(OpenInEditorCommand), nameof(OpenSimulationCommand), nameof(DeleteCommand))]
    public partial IReadOnlyList<HistoryItem> Selection { get; private set; } = [];

    public bool HasSelection => Selection.Count > 0;

    /// <summary>Registro mostrado nos detalhes; nulo quando há nenhum ou vários selecionados.</summary>
    public HistoryItem? Current => Selection.Count == 1 ? Selection[0] : null;

    public bool IsSimulation => Current?.Entry.Outcome == PrintOutcome.Simulated;

    [ObservableProperty]
    public partial bool IsHistoryEmpty { get; private set; }

    [ObservableProperty]
    public partial bool HasNoMatches { get; private set; }

    [ObservableProperty]
    public partial bool HasMore { get; private set; }

    public static string MoreText => $"São mostrados os {PageSize} envios mais recentes. Use a pesquisa para encontrar os anteriores.";

    public override Task ActivateAsync() => LoadAsync();

    public override bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if (key == Key.F && modifiers == ModifierKeys.Control)
        {
            SearchFocusRequested?.Invoke(this, EventArgs.Empty);
            return true;
        }

        return false;
    }

    /// <summary>Recebe a seleção da tabela, que o WPF não permite vincular diretamente.</summary>
    public void SetSelection(IList selected) => Selection = [.. selected.Cast<HistoryItem>()];

    partial void OnSearchTextChanged(string value) => _ = LoadAsync();

    /// <summary>Repete o envio com os mesmos dados, passando pela visualização.</summary>
    [RelayCommand(CanExecute = nameof(HasCurrent))]
    private Task PrintAgainAsync()
    {
        if (GetDocument() is not { } document)
        {
            return Task.CompletedTask;
        }

        var entry = Current!.Entry;
        var printer = _printers.Printers.FirstOrDefault(candidate => candidate.Name == entry.PrinterName);
        return _coordinator.ReviewAsync(document, PrintOptions.Default with { Copies = Math.Max(1, entry.Copies) }, printer);
    }

    private bool HasCurrent() => Current is not null;

    [RelayCommand(CanExecute = nameof(HasCurrent))]
    private Task OpenInEditorAsync() =>
        GetDocument() is { } document ? _loader.OpenDocumentAsync(document) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(CanOpenSimulation))]
    private void OpenSimulation()
    {
        var folder = Current!.Entry.JobReference;
        if (Directory.Exists(folder))
        {
            AppLifetime.OpenPath(folder);
        }
        else
        {
            _notifications.ShowInfo("Os arquivos desta simulação não existem mais.");
        }
    }

    private bool CanOpenSimulation() => IsSimulation && Current!.Entry.JobReference.Length > 0;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task DeleteAsync()
    {
        var selected = Selection;
        var message = selected.Count == 1
            ? "Este registro será excluído do histórico. Esta ação não pode ser desfeita."
            : $"{selected.Count} registros serão excluídos do histórico. Esta ação não pode ser desfeita.";
        if (await _dialogs.ConfirmAsync("Excluir do histórico?", message, "Excluir", isDestructive: true))
        {
            await _history.DeleteAsync([.. selected.Select(item => item.Entry.Id)]);
        }
    }

    [RelayCommand]
    private async Task ClearAsync()
    {
        if (await _dialogs.ConfirmAsync(
            "Limpar todo o histórico?",
            "Todos os registros de impressão serão excluídos. Esta ação não pode ser desfeita. Produtos e modelos não são afetados.",
            "Limpar histórico",
            isDestructive: true))
        {
            await _history.ClearAsync();
            _notifications.ShowSuccess("Histórico limpo.");
        }
    }

    private LabelDocument? GetDocument()
    {
        var document = LabelDocumentSerializer.TryDeserialize(Current?.Entry.DocumentJson);
        if (document is null)
        {
            _notifications.ShowError("A etiqueta deste registro não pôde ser lida.");
        }

        return document;
    }

    private async Task LoadAsync()
    {
        var text = SearchText;
        var found = await _history.SearchAsync(text, PageSize + 1);
        if (text != SearchText)
        {
            return;
        }

        Items.Clear();
        foreach (var entry in found.Take(PageSize))
        {
            Items.Add(new HistoryItem(entry));
        }

        Selection = [];
        HasMore = found.Count > PageSize;
        IsHistoryEmpty = found.Count == 0 && text.Length == 0;
        HasNoMatches = found.Count == 0 && text.Length > 0;
    }
}
