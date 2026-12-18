using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;

namespace LabelStudio.Presentation.ViewModels.Dialogs;

/// <summary>Mostra uma única vez o código de recuperação novo de um administrador.</summary>
public sealed partial class RecoveryCodeDialogViewModel(string code) : DialogViewModel<bool>
{
    public override string Title => "Código de recuperação";

    public override double Width => 460;

    public override ICommand AcceptCommand => DoneCommand;

    public string Code => code;

    public static string Explanation =>
        "Com este código você troca a própria senha se esquecê-la. Anote-o em papel e guarde longe do computador: ele vale uma única "
        + "vez e não será mostrado de novo. O código anterior deixou de valer.";

    [RelayCommand]
    private void Done() => Close(true);
}
