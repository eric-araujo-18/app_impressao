using LabelStudio.Desktop.ViewModels;

namespace LabelStudio.Desktop.Services;

/// <summary>Permite que uma tela leve o usuário a outra sem conhecê-la.</summary>
public sealed class NavigationService
{
    public event EventHandler<AppPage>? Requested;

    public void GoTo(AppPage page) => Requested?.Invoke(this, page);
}
