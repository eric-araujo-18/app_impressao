namespace LabelStudio.Application.Printing;

/// <summary>Escolhas feitas no momento da impressão.</summary>
public sealed record PrintOptions
{
    public const int MaxCopies = 9999;

    public static PrintOptions Default { get; } = new();

    /// <summary>Quantas vezes o documento inteiro é impresso.</summary>
    public int Copies { get; init; } = 1;

    /// <summary>Velocidade apenas para este envio; nulo usa a do modelo de etiqueta ou a da impressora.</summary>
    public int? SpeedIps { get; init; }

    /// <summary>Densidade apenas para este envio; nulo usa a do modelo de etiqueta ou a da impressora.</summary>
    public int? Darkness { get; init; }
}
