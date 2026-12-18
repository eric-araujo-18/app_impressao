using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LabelStudio.Presentation.Controls;

/// <summary>Teclado e mouse das tabelas de consulta.</summary>
internal static class TableInput
{
    /// <summary>Falso para cliques no cabeçalho, na barra de rolagem ou na área vazia.</summary>
    public static bool IsOnRow(DependencyObject? source)
    {
        while (source is not null and not DataGridRow)
        {
            source = source is Visual ? VisualTreeHelper.GetParent(source) : LogicalTreeHelper.GetParent(source);
        }

        return source is not null;
    }

    /// <summary>Executa o comando, se ele estiver disponível.</summary>
    /// <returns>Sempre verdadeiro, para marcar o evento como tratado.</returns>
    public static bool Run(ICommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }

        return true;
    }
}
