using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.Editing;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;

namespace LabelStudio.Desktop.ViewModels.Dialogs;

/// <summary>Grava a etiqueta em edição como um modelo novo ou atualiza o modelo de onde ela veio.</summary>
public sealed partial class SaveTemplateDialogViewModel : DialogViewModel<LabelTemplate>
{
    private readonly LabelEditingSession _session;
    private readonly ITemplateService _templates;
    private readonly LabelTemplate? _original;

    /// <param name="session">Etiqueta em edição.</param>
    /// <param name="templates">Modelos salvos.</param>
    /// <param name="original">Modelo de origem, quando ainda existe.</param>
    /// <param name="suggestedName">Nome livre para um modelo novo.</param>
    public SaveTemplateDialogViewModel(
        LabelEditingSession session,
        ITemplateService templates,
        LabelTemplate? original,
        string suggestedName)
    {
        _session = session;
        _templates = templates;
        _original = original;
        IsUpdate = original is not null;
        Name = suggestedName;
        Description = original?.Description ?? string.Empty;
    }

    public override string Title => "Salvar modelo";

    public override ICommand AcceptCommand => SaveCommand;

    public bool CanUpdate => _original is not null;

    public string UpdateText => $"Atualizar \"{_original?.Name}\"";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNew))]
    public partial bool IsUpdate { get; set; }

    public bool IsNew
    {
        get => !IsUpdate;
        set => IsUpdate = !value;
    }

    [ObservableProperty]
    public partial string Name { get; set; }

    [ObservableProperty]
    public partial string Description { get; set; }

    [ObservableProperty]
    public partial string Error { get; private set; } = string.Empty;

    public static int NameMaxLength => LabelTemplate.NameMaxLength;

    public static int DescriptionMaxLength => LabelTemplate.DescriptionMaxLength;

    [RelayCommand]
    private async Task SaveAsync()
    {
        var template = IsUpdate && _original is not null ? _original : new LabelTemplate { Name = Name };
        template.Description = Description;
        _session.CopyTo(template);
        var result = await _templates.SaveAsync(template);
        Error = result.ErrorMessage;
        if (result.Succeeded)
        {
            Close(result.Value);
        }
    }
}
