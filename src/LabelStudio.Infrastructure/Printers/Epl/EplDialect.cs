using LabelStudio.Domain.Enums;

namespace LabelStudio.Infrastructure.Printers.Epl;

/// <summary>
/// Diferenças entre EPL2 (Eltron/Zebra) e PPLB (Argox), que compartilham a mesma sintaxe. O modo Peel Off, por exemplo, é
/// a opção P em EPL2 e N em PPLB.
/// </summary>
internal sealed record EplDialect(PrinterLanguage Language, char PeelOffOption)
{
    public static EplDialect Epl2 { get; } = new(PrinterLanguage.Epl, 'P');

    public static EplDialect Pplb { get; } = new(PrinterLanguage.Pplb, 'N');
}
