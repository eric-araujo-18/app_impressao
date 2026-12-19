using LabelStudio.Domain.Enums;

namespace LabelStudio.Domain.Entities;

/// <summary>
/// Período em que o caixa da loja ficou aberto: do valor inicial da gaveta até a contagem no fechamento. Só há um caixa aberto por vez,
/// e as vendas e recebimentos desse período entram nele pelo horário em que foram registrados.
/// </summary>
public sealed class CashSession
{
    public const int SourceMaxLength = 80;
    public const int NotesMaxLength = 300;
    public const string LeftoverSource = "Sobra do caixa anterior";

    public int Id { get; set; }

    /// <summary>Número sequencial, sem repetição.</summary>
    public long Number { get; set; }

    public DateTime OpenedAtUtc { get; set; }

    public string OpenedBy { get; set; } = string.Empty;

    /// <summary>Dinheiro na gaveta ao abrir, o troco inicial.</summary>
    public decimal OpeningAmount { get; set; }

    /// <summary>De onde veio o troco inicial, como "Sobra do caixa anterior".</summary>
    public string OpeningSource { get; set; } = string.Empty;

    public string OpeningNotes { get; set; } = string.Empty;

    public DateTime? ClosedAtUtc { get; set; }

    public string ClosedBy { get; set; } = string.Empty;

    /// <summary>Dinheiro que deveria estar na gaveta no fechamento, pelas contas do sistema naquele momento.</summary>
    public decimal? ExpectedAmount { get; set; }

    /// <summary>Dinheiro contado na gaveta no fechamento.</summary>
    public decimal? CountedAmount { get; set; }

    /// <summary>Parte do contado que ficou na gaveta para o próximo caixa; o resto foi guardado ou depositado.</summary>
    public decimal? LeftInDrawer { get; set; }

    public string ClosingNotes { get; set; } = string.Empty;

    public List<CashEntry> Entries { get; set; } = [];

    public bool IsOpen => ClosedAtUtc is null;

    /// <summary>Sobra (positiva) ou falta (negativa) na contagem do fechamento.</summary>
    public decimal? Difference => CountedAmount - ExpectedAmount;

    public string NumberText => Number.ToString("000000", System.Globalization.CultureInfo.InvariantCulture);

    public override string ToString() => $"Caixa {NumberText}";
}

/// <summary>Reforço, sangria ou despesa lançada no caixa aberto.</summary>
public sealed class CashEntry
{
    public const int DescriptionMaxLength = 120;

    public int Id { get; set; }

    public int CashSessionId { get; set; }

    public CashEntryKind Kind { get; set; }

    /// <summary>Sempre positivo; <see cref="CashEntryKind"/> diz se entrou ou saiu da gaveta.</summary>
    public decimal Amount { get; set; }

    public string Description { get; set; } = string.Empty;

    public DateTime OccurredAtUtc { get; set; }

    public string RegisteredBy { get; set; } = string.Empty;

    /// <summary>O valor com o sinal do efeito na gaveta.</summary>
    public decimal SignedAmount => Kind.Sign() * Amount;
}
