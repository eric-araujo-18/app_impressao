namespace LabelStudio.Rendering.Components;

/// <summary>
/// Limites de legibilidade adotados para a barra mais fina (módulo). Com 0,125 mm por ponto a 203 dpi, o menor módulo
/// aceito é de 2 pontos (0,25 mm); a 300 dpi são aceitos 2 pontos (0,17 mm) com aviso.
/// </summary>
internal static class BarcodeSizing
{
    /// <summary>Abaixo disto leitores comuns falham e a própria impressão térmica borra as barras.</summary>
    public const double MinModuleMm = 0.165;

    /// <summary>A partir disto a leitura é confiável com leitores comuns.</summary>
    public const double RecommendedModuleMm = 0.245;

    /// <summary>Maior módulo escolhido automaticamente; barras mais largas não melhoram a leitura.</summary>
    public const double MaxAutomaticModuleMm = 0.5;

    /// <summary>Altura de barras a partir da qual a leitura tolera pequenas inclinações do leitor.</summary>
    public const double RecommendedBarHeightMm = 5;

    public const double MinBarHeightMm = 2;
}
