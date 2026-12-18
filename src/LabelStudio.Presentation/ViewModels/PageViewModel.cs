using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace LabelStudio.Presentation.ViewModels;

/// <summary>Base das telas. Cada uma existe uma única vez e mantém o próprio estado.</summary>
public abstract class PageViewModel : ObservableObject
{
    /// <summary>Verdadeiro enquanto a tela é a exibida. As demais existem, mas não precisam acompanhar cada mudança nos dados.</summary>
    public bool IsActive { get; internal set; }

    /// <summary>Chamado sempre que a tela passa a ser exibida.</summary>
    public virtual Task ActivateAsync() => Task.CompletedTask;

    /// <summary>Atalhos de teclado próprios da tela.</summary>
    /// <returns>Verdadeiro quando o atalho foi usado.</returns>
    public virtual bool HandleShortcut(Key key, ModifierKeys modifiers) => false;

    /// <summary>Descarta o que foi alterado na tela e ainda não foi gravado. Chamado quando quem estava usando o aplicativo sai.</summary>
    public virtual void Abandon()
    {
    }

    /// <summary>Executa um comando respeitando a condição dele; usado pelos atalhos.</summary>
    protected static bool Run(ICommand command, object? parameter = null)
    {
        if (command.CanExecute(parameter))
        {
            command.Execute(parameter);
        }

        return true;
    }
}
