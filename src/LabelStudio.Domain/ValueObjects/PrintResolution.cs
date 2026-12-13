using System.Globalization;

namespace LabelStudio.Domain.ValueObjects;

/// <summary>
/// Resolução efetiva de uma impressora e conversão entre medidas físicas e pontos.
/// </summary>
/// <remarks>
/// Cabeças térmicas vendidas como "203 dpi" têm exatamente 8 pontos por milímetro (203,2 dpi), como
/// confirma o manual da Elgin L42 Pro Full ("a cada 8 pontos = 1 mm"). Usar 203/25,4 acumularia
/// 0,1 mm de erro a cada 100 mm, por isso a densidade real é tratada separadamente do valor nominal.
/// </remarks>
public readonly record struct PrintResolution
{
    private const double MillimetersPerInch = 25.4;
    private const double PointsPerInch = 72;

    private PrintResolution(int dpi, double dotsPerMillimeter)
    {
        Dpi = dpi;
        DotsPerMillimeter = dotsPerMillimeter;
    }

    /// <summary>Resolução nominal, como aparece na ficha técnica.</summary>
    public int Dpi { get; }

    /// <summary>Quantidade real de pontos por milímetro.</summary>
    public double DotsPerMillimeter { get; }

    public static PrintResolution Dpi203 { get; } = new(203, 8d);

    public static PrintResolution Dpi300 { get; } = new(300, 300 / MillimetersPerInch);

    /// <summary>Obtém a resolução a partir do valor nominal em pontos por polegada.</summary>
    public static PrintResolution FromDpi(int dpi)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(dpi, 50);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(dpi, 4800);
        return dpi switch
        {
            203 => Dpi203,
            300 => Dpi300,
            _ => new PrintResolution(dpi, dpi / MillimetersPerInch),
        };
    }

    /// <summary>Converte milímetros para o ponto inteiro mais próximo.</summary>
    public int ToDots(double millimeters) =>
        (int)Math.Round(millimeters * DotsPerMillimeter, MidpointRounding.AwayFromZero);

    /// <summary>Converte milímetros para pontos sem arredondar.</summary>
    public double ToExactDots(double millimeters) => millimeters * DotsPerMillimeter;

    /// <summary>Converte pontos da impressora para milímetros.</summary>
    public double ToMillimeters(double dots) => dots / DotsPerMillimeter;

    /// <summary>Converte pontos tipográficos (1/72 pol.) para pontos da impressora.</summary>
    public double PointsToDots(double points) => points / PointsPerInch * MillimetersPerInch * DotsPerMillimeter;

    /// <summary>Converte pontos da impressora para pontos tipográficos (1/72 pol.).</summary>
    public double DotsToPoints(double dots) => dots / DotsPerMillimeter / MillimetersPerInch * PointsPerInch;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Dpi} dpi");
}
