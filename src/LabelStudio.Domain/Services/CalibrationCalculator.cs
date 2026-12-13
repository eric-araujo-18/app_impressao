namespace LabelStudio.Domain.Services;

/// <summary>Deslocamento de calibração, em milímetros. Positivo move a impressão para a direita e para baixo.</summary>
public readonly record struct CalibrationOffset(double XMm, double YMm);

/// <summary>Calcula a calibração a partir da moldura da etiqueta de teste.</summary>
public static class CalibrationCalculator
{
    /// <summary>Distância teórica entre a moldura da etiqueta de teste e cada borda do papel.</summary>
    public const double FrameDistanceMm = 2;

    /// <summary>
    /// Soma à calibração atual a diferença entre a distância esperada e a medida com a régua. Se a moldura saiu a 3 mm da
    /// borda esquerda, por exemplo, a impressão precisa andar 1 mm para a esquerda.
    /// </summary>
    public static CalibrationOffset Calculate(CalibrationOffset current, double measuredLeftMm, double measuredTopMm) => new(
        Math.Round(current.XMm + FrameDistanceMm - measuredLeftMm, 2),
        Math.Round(current.YMm + FrameDistanceMm - measuredTopMm, 2));
}
