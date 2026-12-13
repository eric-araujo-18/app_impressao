using LabelStudio.Application.Scenes;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Interfaces.Rendering;

/// <summary>Grava etiquetas em formatos de arquivo.</summary>
public interface ILabelImageWriter
{
    /// <summary>PNG em 1 bit equivalente ao que a impressora recebe, com a resolução física gravada no arquivo.</summary>
    byte[] WritePng(MonochromeBitmap bitmap, PrintResolution resolution);

    /// <summary>PDF vetorial em tamanho real, uma página por formulário.</summary>
    void WritePdf(LabelScene scene, Stream output);
}
