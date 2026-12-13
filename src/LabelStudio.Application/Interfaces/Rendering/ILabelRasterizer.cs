using LabelStudio.Application.Scenes;

namespace LabelStudio.Application.Interfaces.Rendering;

/// <summary>Converte itens posicionados em pontos pretos e brancos, na resolução exata da impressora.</summary>
public interface ILabelRasterizer
{
    /// <summary>Imagem da página inteira.</summary>
    MonochromeBitmap Rasterize(ScenePage page);

    /// <summary>Imagem de uma área, apenas com os itens informados, na ordem recebida.</summary>
    MonochromeBitmap Rasterize(IEnumerable<SceneItem> items, DotRect area);
}
