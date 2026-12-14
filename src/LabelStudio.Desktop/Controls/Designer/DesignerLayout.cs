using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Desktop.Controls.Designer;

/// <summary>Etiqueta como aparece na área de desenho.</summary>
/// <param name="Slot">Posição na composição.</param>
/// <param name="ContentIndex">Conteúdo mostrado; nulo quando a posição fica em branco.</param>
/// <param name="Bounds">Área em milímetros.</param>
public sealed record DesignerLabel(int Slot, int? ContentIndex, RectMm Bounds);

/// <summary>
/// Composição no espaço da tela, em milímetros. Durante a edição o conteúdo fica sempre no sentido de leitura: quando a
/// etiqueta é impressa girada, é o papel que aparece girado.
/// </summary>
public sealed class DesignerLayout
{
    private DesignerLayout(CompositionLayout composition, bool isSinglePaper, LabelOrientation rotation)
    {
        PageSize = composition.Size;
        Paper = new PaperShape(PageSize, [.. composition.Labels.Select(label => (label.Bounds, label.ContentIndex is null))], isSinglePaper);
        Rotation = rotation;
        Size = rotation is LabelOrientation.Rotated90 or LabelOrientation.Rotated270
            ? new SizeMm(PageSize.Height, PageSize.Width)
            : PageSize;
        Labels = [.. composition.Labels.Select(label => new DesignerLabel(label.Slot, label.ContentIndex, ToView(label.Bounds)))];
    }

    /// <summary>Tamanho físico da composição, no sentido de saída do papel.</summary>
    public SizeMm PageSize { get; }

    /// <summary>Papel da composição, no sentido de saída da impressora.</summary>
    public PaperShape Paper { get; }

    /// <summary>Giro do conteúdo que a tela desfaz.</summary>
    public LabelOrientation Rotation { get; }

    /// <summary>Tamanho da composição como aparece na tela.</summary>
    public SizeMm Size { get; }

    public IReadOnlyList<DesignerLabel> Labels { get; }

    /// <param name="document">Etiqueta em edição.</param>
    /// <param name="compositionIndex">Composição exibida.</param>
    /// <param name="isUpright">Verdadeiro para editar; falso para mostrar o papel como sai da impressora.</param>
    public static DesignerLayout Create(LabelDocument document, int compositionIndex, bool isUpright)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new DesignerLayout(
            CompositionGeometry.GetComposition(document, compositionIndex),
            IsSinglePaper(document.Composition),
            isUpright ? document.Orientation : LabelOrientation.Normal);
    }

    /// <summary>Indica se as etiquetas da composição ficam todas no mesmo adesivo ou tag.</summary>
    public static bool IsSinglePaper(CompositionSettings composition)
    {
        ArgumentNullException.ThrowIfNull(composition);
        return composition is { Count: > 1, Arrangement: LabelArrangement.Stacked } && !composition.UsesOneFormPerLabel;
    }

    /// <summary>Converte uma área física do papel para a tela.</summary>
    public RectMm ToView(RectMm area) => Rotation switch
    {
        LabelOrientation.Rotated90 => new(area.Y, PageSize.Width - area.Right, area.Height, area.Width),
        LabelOrientation.Rotated180 => new(PageSize.Width - area.Right, PageSize.Height - area.Bottom, area.Width, area.Height),
        LabelOrientation.Rotated270 => new(PageSize.Height - area.Bottom, area.X, area.Height, area.Width),
        _ => area,
    };
}
