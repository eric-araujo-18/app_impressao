using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;

namespace LabelStudio.Desktop.ViewModels;

/// <summary>Tom usado para apresentar o resultado de um envio.</summary>
public enum OutcomeTone
{
    Neutral,
    Success,
    Warning,
    Danger,
}

/// <summary>Registro do histórico com textos prontos para a tela.</summary>
public sealed class HistoryItem(PrintHistoryEntry entry)
{
    public PrintHistoryEntry Entry => entry;

    public DateTime RequestedAtUtc => entry.RequestedAtUtc;

    public string PrinterName => entry.PrinterName;

    public string TemplateName => entry.TemplateName.Length > 0 ? entry.TemplateName : "Sem modelo";

    /// <summary>O que melhor identifica o envio: os produtos ou, sem eles, o modelo.</summary>
    public string Title => ProductSummary.Length > 0 ? ProductSummary : TemplateName;

    /// <summary>Primeiro produto e quantos outros há.</summary>
    public string ProductSummary => Products switch
    {
        [] => string.Empty,
        [var single] => single,
        [var first, .. var others] => $"{first} e mais {others.Length}",
    };

    public string ProductList => Products.Length == 0 ? "Nenhum produto informado" : string.Join(Environment.NewLine, Products);

    /// <summary>Configurações usadas, uma por linha.</summary>
    public string SettingsText => string.Join(Environment.NewLine, Split(entry.Settings, ';'));

    public int TotalLabels => entry.TotalLabels;

    public string TotalText => entry.TotalLabels == 1 ? "1 etiqueta" : $"{entry.TotalLabels:N0} etiquetas";

    /// <summary>O que se sabe sobre o envio. "Impressa" nunca é afirmado.</summary>
    public string OutcomeText => entry.Outcome switch
    {
        PrintOutcome.Simulated => "Simulação",
        PrintOutcome.Queued => "Na fila do Windows",
        PrintOutcome.SpoolerCompleted => "Enviada pelo Windows",
        PrintOutcome.SentToDevice => "Enviada à impressora",
        PrintOutcome.DeviceConfirmed => "Recebida sem erros",
        _ => "Falhou",
    };

    public OutcomeTone Tone => entry.Outcome switch
    {
        PrintOutcome.Simulated => OutcomeTone.Neutral,
        PrintOutcome.Queued => OutcomeTone.Warning,
        PrintOutcome.Failed => OutcomeTone.Danger,
        _ => OutcomeTone.Success,
    };

    public string LanguageText => entry.Language.ToDisplayName();

    public string CopiesText => $"{(entry.Copies == 1 ? "1 cópia" : $"{entry.Copies:N0} cópias")}, {entry.LabelsPerComposition} por vez";

    /// <summary>Texto que os leitores de tela anunciam quando o item aparece em uma lista.</summary>
    public override string ToString() => $"{entry.RequestedAtUtc.ToLocalTime():g}. {Title}. {TotalText}. {OutcomeText}";

    private string[] Products => Split(entry.Products, '\n');

    private static string[] Split(string text, char separator) =>
        text.Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
