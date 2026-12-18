using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Domain.ValueObjects;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Base dos cadastros: grava com Enter, mostra o que precisa ser corrigido e pergunta antes de descartar o que foi digitado.</summary>
public abstract partial class EditorDialogViewModel<T>(DialogService dialogs) : DialogViewModel<T>
{
    private bool _isTracking;
    private bool _isDirty;
    private bool _isAsking;

    public override ICommand? AcceptCommand => SaveCommand;

    /// <summary>O que impediu a gravação.</summary>
    public ObservableCollection<ValidationIssue> Issues { get; } = [];

    public override void Cancel()
    {
        if (!_isDirty)
        {
            base.Cancel();
        }
        else if (!_isAsking)
        {
            _ = ConfirmDiscardAsync();
        }
    }

    protected abstract Task<OperationResult<T>> SubmitAsync();

    /// <summary>A partir daqui, qualquer mudança conta como digitação do usuário. Chame depois de preencher os campos.</summary>
    protected void TrackChanges() => _isTracking = true;

    /// <summary>Anota uma mudança feita fora das propriedades, como em uma linha de tabela.</summary>
    protected void MarkChanged() => _isDirty |= _isTracking;

    /// <summary>Propriedades que só mudam a apresentação, como mostrar mais campos: mudá-las não é digitação.</summary>
    protected virtual bool IsPresentation(string? propertyName) => false;

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnPropertyChanged(e);
        if (!IsPresentation(e.PropertyName))
        {
            MarkChanged();
        }
    }

    protected void ShowIssues(IEnumerable<ValidationIssue> issues)
    {
        Issues.Clear();
        foreach (var issue in issues)
        {
            Issues.Add(issue);
        }
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        var result = await SubmitAsync();
        ShowIssues(result.Issues);
        if (result.Succeeded)
        {
            Close(result.Value);
        }
    }

    private async Task ConfirmDiscardAsync()
    {
        _isAsking = true;
        try
        {
            if (await dialogs.ConfirmAsync("Descartar as alterações?", "O que você digitou nesta janela será perdido.", "Descartar", isDestructive: true))
            {
                Close(default);
            }
        }
        finally
        {
            _isAsking = false;
        }
    }
}
