namespace LabelStudio.Domain.Services;

/// <summary>
/// Lucro estimado de um preço. É uma conta simples entre venda e custo: não considera impostos, taxas nem despesas e não tem valor
/// contábil ou fiscal.
/// </summary>
/// <param name="Amount">Venda menos custo, por unidade.</param>
/// <param name="MarginPercent">Parte do preço de venda que é lucro: (venda − custo) ÷ venda.</param>
public sealed record Profit(decimal Amount, decimal MarginPercent)
{
    /// <summary>Fórmula apresentada ao usuário junto dos valores.</summary>
    public const string Formula = "Lucro = venda − custo. Margem = lucro ÷ venda. Estimativa, sem impostos, taxas ou despesas.";

    /// <returns>Nulo quando falta o custo ou o preço.</returns>
    public static Profit? Calculate(decimal? cost, decimal? price) =>
        cost is { } paid && price is > 0 and { } sold
            ? new Profit(sold - paid, decimal.Round((sold - paid) / sold * 100, 2, MidpointRounding.AwayFromZero))
            : null;

    /// <summary>Lucro em porcentagem do preço de compra, como se calcula o preço na loja: (venda − custo) ÷ custo.</summary>
    /// <returns>Nulo quando falta o custo ou o preço, ou quando o custo é zero.</returns>
    public static decimal? MarkupPercent(decimal? cost, decimal? price) =>
        cost is > 0 and { } paid && price is { } sold
            ? decimal.Round((sold - paid) / paid * 100, 2, MidpointRounding.AwayFromZero)
            : null;

    /// <summary>Preço de venda que dá o lucro pedido sobre o custo, arredondado aos centavos.</summary>
    /// <returns>Nulo quando falta o custo ou a porcentagem.</returns>
    public static decimal? PriceForMarkup(decimal? cost, decimal? markupPercent) =>
        cost is { } paid && markupPercent is { } percent
            ? decimal.Round(paid * (1 + (percent / 100)), 2, MidpointRounding.AwayFromZero)
            : null;
}
