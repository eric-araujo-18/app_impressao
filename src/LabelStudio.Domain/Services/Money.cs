namespace LabelStudio.Domain.Services;

/// <summary>Contas com dinheiro em centavos exatos.</summary>
public static class Money
{
    public const decimal Cent = 0.01m;

    /// <summary>Arredonda para centavos; meio centavo sobe, como se faz no comércio.</summary>
    public static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Divide um valor proporcionalmente aos pesos sem sobrar nem faltar centavo: cada parte recebe os centavos inteiros e o resto vai
    /// para as que mais perderam no arredondamento. Nenhuma parte passa do próprio peso quando o valor não passa da soma deles.
    /// </summary>
    public static IReadOnlyList<decimal> Allocate(decimal total, IReadOnlyList<decimal> weights)
    {
        ArgumentNullException.ThrowIfNull(weights);
        var parts = new decimal[weights.Count];
        var sum = weights.Sum();
        if (sum <= 0 || total == 0)
        {
            return parts;
        }

        var remainders = new decimal[weights.Count];
        for (var index = 0; index < weights.Count; index++)
        {
            var exact = total * weights[index] / sum;
            parts[index] = decimal.Floor(exact / Cent) * Cent;
            remainders[index] = exact - parts[index];
        }

        var missing = (int)decimal.Round((total - parts.Sum()) / Cent);
        foreach (var index in Enumerable.Range(0, weights.Count)
            .OrderByDescending(index => remainders[index])
            .ThenByDescending(index => weights[index])
            .Take(missing))
        {
            parts[index] += Cent;
        }

        return parts;
    }
}
