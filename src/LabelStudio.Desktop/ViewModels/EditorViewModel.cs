using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Editing;
using LabelStudio.Application.Services;
using LabelStudio.Desktop.Services;
using LabelStudio.Desktop.ViewModels.Dialogs;
using LabelStudio.Desktop.ViewModels.Editor;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Desktop.ViewModels;

/// <summary>Abas do painel esquerdo do editor.</summary>
public enum EditorPanel
{
    Content,
    Label,
    Element,
}

/// <summary>Tela de criação: painéis à esquerda, desenho à direita e ações de salvar e imprimir no rodapé.</summary>
public sealed partial class EditorViewModel : PageViewModel
{
    private readonly LabelEditingSession _session;
    private readonly ITemplateService _templates;
    private readonly EditorLoader _loader;
    private readonly DialogService _dialogs;
    private readonly NotificationService _notifications;

    public EditorViewModel(
        LabelEditingSession session,
        ContentPanelViewModel content,
        LabelPanelViewModel label,
        ElementPanelViewModel element,
        CanvasViewModel canvas,
        EditorPrintViewModel print,
        ITemplateService templates,
        EditorLoader loader,
        DialogService dialogs,
        NotificationService notifications)
    {
        _session = session;
        _templates = templates;
        _loader = loader;
        _dialogs = dialogs;
        _notifications = notifications;
        Content = content;
        Label = label;
        Element = element;
        Canvas = canvas;
        Print = print;
        session.Changed += (_, _) => Refresh();
        canvas.ElementPicked += (_, _) => Panel = EditorPanel.Element;
        canvas.ElementActivated += (_, activated) => EditContent(activated);
        content.FormattingRequested += (_, _) => Panel = EditorPanel.Element;
        templates.Changed += async (_, _) => await RefreshTemplatesAsync();
    }

    public ContentPanelViewModel Content { get; }

    public LabelPanelViewModel Label { get; }

    public ElementPanelViewModel Element { get; }

    public CanvasViewModel Canvas { get; }

    public EditorPrintViewModel Print { get; }

    [ObservableProperty]
    public partial EditorPanel Panel { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<LabelTemplate> Templates { get; private set; } = [];

    /// <summary>Modelo em uso; escolher outro o abre, mantendo os dados já preenchidos.</summary>
    public LabelTemplate? SelectedTemplate
    {
        get => Templates.FirstOrDefault(template => template.Id == _session.TemplateId);
        set
        {
            if (value is not null && value.Id != _session.TemplateId)
            {
                _ = OpenTemplateAsync(value.Id);
            }
        }
    }

    public bool HasUnsavedChanges => _session.HasUnsavedChanges;

    public override Task ActivateAsync() => RefreshTemplatesAsync();

    public override bool HandleShortcut(Key key, ModifierKeys modifiers) => (key, modifiers) switch
    {
        (Key.S, ModifierKeys.Control) => Run(SaveTemplateCommand),
        (Key.P, ModifierKeys.Control) => Run(Print.PrintCommand),
        (Key.P, ModifierKeys.Control | ModifierKeys.Shift) => Run(Print.PreviewCommand),
        (Key.Z, ModifierKeys.Control) => Run(UndoCommand),
        (Key.Y, ModifierKeys.Control) or (Key.Z, ModifierKeys.Control | ModifierKeys.Shift) => Run(RedoCommand),
        (Key.D, ModifierKeys.Control) => Run(Element.DuplicateCommand),
        (Key.R, ModifierKeys.Control) => ToggleResult(),
        (Key.D0 or Key.NumPad0, ModifierKeys.Control) => Run(Canvas.ZoomToFitCommand),
        (Key.D1 or Key.NumPad1, ModifierKeys.Control) => Run(Canvas.ZoomToActualSizeCommand),
        (Key.OemPlus or Key.Add, ModifierKeys.Control) => Run(Canvas.ZoomInCommand),
        (Key.OemMinus or Key.Subtract, ModifierKeys.Control) => Run(Canvas.ZoomOutCommand),
        _ => false,
    };

    [RelayCommand]
    private async Task NewLabelAsync() => await _loader.NewLabelAsync();

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo() => _session.Undo();

    private bool CanUndo() => _session.CanUndo;

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo() => _session.Redo();

    private bool CanRedo() => _session.CanRedo;

    [RelayCommand]
    private async Task SaveTemplateAsync()
    {
        var original = _session.TemplateId is { } id ? await _templates.FindAsync(id) : null;
        var suggestion = await _templates.GetAvailableNameAsync(original?.Name ?? (_session.Document.Name.Length > 0 ? _session.Document.Name : "Meu modelo"));
        if (await _dialogs.ShowAsync(new SaveTemplateDialogViewModel(_session, _templates, original, suggestion)) is { } saved)
        {
            _session.MarkSaved(saved.Id, saved.Name);
            _notifications.ShowSuccess($"Modelo \"{saved.Name}\" salvo.");
        }
    }

    /// <summary>Apaga os dados digitados. Pode ser desfeito, por isso não pede confirmação.</summary>
    [RelayCommand]
    private void ClearFields()
    {
        _session.ClearContents();
        Panel = EditorPanel.Content;
        _notifications.ShowSuccess("Campos limpos.", "Desfazer", _session.Undo);
    }

    private bool ToggleResult()
    {
        Canvas.IsResultVisible = !Canvas.IsResultVisible;
        return true;
    }

    private async Task OpenTemplateAsync(int id)
    {
        if (!await _loader.OpenTemplateAsync(id))
        {
            // O usuário desistiu: a caixa de seleção volta para o modelo em uso.
            OnPropertyChanged(nameof(SelectedTemplate));
        }
    }

    /// <summary>Dois cliques no desenho levam ao campo onde o conteúdo é digitado.</summary>
    private void EditContent(LabelElement element)
    {
        if (element.Kind == ElementKind.StaticText)
        {
            Panel = EditorPanel.Element;
            Element.RequestTextFocus();
        }
        else if (element.Kind.IsDataField())
        {
            Panel = EditorPanel.Content;
            Content.RequestFocus(element.Kind);
        }
    }

    private async Task RefreshTemplatesAsync()
    {
        Templates = await _templates.GetAllAsync();
        if (_session.TemplateId is { } id)
        {
            var current = Templates.FirstOrDefault(template => template.Id == id);
            if (current is null)
            {
                _session.DetachTemplate();
            }
            else if (current.Name != _session.Document.Name)
            {
                _session.RenameTemplate(current.Name);
            }
        }

        OnPropertyChanged(nameof(SelectedTemplate));
    }

    private void Refresh()
    {
        OnPropertyChanged(nameof(SelectedTemplate));
        OnPropertyChanged(nameof(HasUnsavedChanges));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
    }
}
