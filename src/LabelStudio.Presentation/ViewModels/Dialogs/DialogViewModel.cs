using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace LabelStudio.Presentation.ViewModels.Dialogs;

/// <summary>Base dos diálogos exibidos dentro da janela.</summary>
public abstract partial class DialogViewModel : ObservableObject
{
    public abstract string Title { get; }

    /// <summary>Largura preferida; em janelas menores o diálogo encolhe.</summary>
    public virtual double Width => 480;

    /// <summary>Diálogos grandes, como a visualização de impressão, ocupam toda a altura disponível.</summary>
    public virtual bool IsTall => false;

    /// <summary>Ação principal, acionada pela tecla Enter; nula quando não há uma.</summary>
    public virtual ICommand? AcceptCommand => null;

    /// <summary>Fecha sem resultado. Também é acionado pela tecla Esc.</summary>
    [RelayCommand]
    public abstract void Cancel();

    /// <summary>Fecha sem resultado e sem perguntar nada, como quando outra pessoa entra no aplicativo.</summary>
    public virtual void Abandon() => Cancel();

    /// <summary>Texto que os leitores de tela anunciam quando o diálogo aparece.</summary>
    public override string ToString() => Title;
}

/// <summary>Diálogo com resultado.</summary>
public abstract class DialogViewModel<T> : DialogViewModel
{
    private readonly TaskCompletionSource<T?> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<T?> Completion => _completion.Task;

    public override void Cancel() => Close(default);

    public sealed override void Abandon() => Close(default);

    protected void Close(T? result) => _completion.TrySetResult(result);
}
