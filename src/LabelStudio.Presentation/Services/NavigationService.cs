namespace LabelStudio.Presentation.Services;

/// <summary>Permite que uma tela leve o usuário a outra sem conhecê-la. Cada aplicativo tem a própria lista de telas.</summary>
public sealed class NavigationService
{
    public event EventHandler<Enum>? Requested;

    public void GoTo(Enum page) => Requested?.Invoke(this, page);
}
