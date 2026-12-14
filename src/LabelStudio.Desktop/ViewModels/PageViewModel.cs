using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;

namespace LabelStudio.Desktop.ViewModels;

/// <summary>Telas acessíveis pela navegação lateral.</summary>
public enum AppPage
{
    Home,
    Editor,
    Products,
    Templates,
    History,
    Printers,
    Settings,
}

/// <summary>Base das telas. Cada uma existe uma única vez e mantém o próprio estado.</summary>
public abstract class PageViewModel : ObservableObject
{
    /// <summary>Chamado sempre que a tela passa a ser exibida.</summary>
    public virtual Task ActivateAsync() => Task.CompletedTask;

    /// <summary>Atalhos de teclado próprios da tela.</summary>
    /// <returns>Verdadeiro quando o atalho foi usado.</returns>
    public virtual bool HandleShortcut(Key key, ModifierKeys modifiers) => false;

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
