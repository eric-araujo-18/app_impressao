using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Scenes;

/// <summary>Área de uma etiqueta dentro da página.</summary>
/// <param name="Bounds">Área física, em pontos.</param>
/// <param name="Slot">Posição na composição.</param>
/// <param name="ContentIndex">Conteúdo exibido; nulo quando a posição fica em branco.</param>
public sealed record SceneLabel(DotRect Bounds, int Slot, int? ContentIndex);

/// <summary>Página em pontos: uma composição inteira no preview ou um formulário físico na impressão.</summary>
public sealed record ScenePage
{
    public required int WidthDots { get; init; }

    public required int HeightDots { get; init; }

    public required SizeMm Size { get; init; }

    public required int CompositionIndex { get; init; }

    public required IReadOnlyList<SceneLabel> Labels { get; init; }

    /// <summary>Itens na ordem de desenho, do fundo para a frente.</summary>
    public required IReadOnlyList<SceneItem> Items { get; init; }

    public DotRect Area => new(0, 0, WidthDots, HeightDots);

    /// <summary>Itens que realmente vão para o papel.</summary>
    public IEnumerable<SceneItem> PrintableItems => Items.Where(item => !item.IsPlaceholder);
}

/// <summary>Resultado do layout: páginas posicionadas na resolução da impressora e os problemas encontrados.</summary>
public sealed record LabelScene(PrintResolution Resolution, IReadOnlyList<ScenePage> Pages, IReadOnlyList<ValidationIssue> Issues);
