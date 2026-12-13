using LabelStudio.Application.Scenes;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Interfaces.Rendering;

/// <summary>Correção da posição de impressão, em pontos. Positivo desloca para a direita e para baixo.</summary>
public readonly record struct DotOffset(int X, int Y)
{
    public static DotOffset None => default;
}

/// <summary>Converte o documento, em milímetros, em itens posicionados na resolução da impressora.</summary>
public interface ILabelLayoutEngine
{
    /// <summary>Layout de uma composição inteira, como será vista no material.</summary>
    /// <param name="document">Documento da etiqueta.</param>
    /// <param name="resolution">Resolução da impressora de destino.</param>
    /// <param name="compositionIndex">Composição desejada, a partir de zero.</param>
    /// <param name="includePlaceholders">Inclui textos de exemplo para campos vazios, marcados como não imprimíveis.</param>
    LabelScene LayoutComposition(
        LabelDocument document,
        PrintResolution resolution,
        int compositionIndex = 0,
        bool includePlaceholders = false);

    /// <summary>Layout dos formulários físicos, na ordem em que serão enviados à impressora.</summary>
    LabelScene LayoutForms(LabelDocument document, PrintResolution resolution, DotOffset offset = default);
}
