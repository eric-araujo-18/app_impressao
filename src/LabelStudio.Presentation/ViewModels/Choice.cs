namespace LabelStudio.Presentation.ViewModels;

/// <summary>Opção de uma lista: o valor e o nome apresentado.</summary>
public sealed record Choice<T>(T Value, string Name, string Description = "")
{
    /// <summary>Usado por leitores de tela e pela busca por digitação nas listas.</summary>
    public override string ToString() => Name;
}
