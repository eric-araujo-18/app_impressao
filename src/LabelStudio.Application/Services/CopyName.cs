namespace LabelStudio.Application.Services;

/// <summary>Nomes para cópias, respeitando o tamanho máximo do campo.</summary>
public static class CopyName
{
    private const string Suffix = " (cópia)";

    public static string Create(string original, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(original);
        var available = maxLength - Suffix.Length;
        var name = original.Length > available ? original[..available].TrimEnd() : original;
        return name + Suffix;
    }

    /// <summary>Acrescenta um número quando o nome já existe: "Modelo 2", "Modelo 3"…</summary>
    public static string WithNumber(string name, int number, int maxLength)
    {
        ArgumentNullException.ThrowIfNull(name);
        var suffix = $" {number}";
        var available = maxLength - suffix.Length;
        return (name.Length > available ? name[..available].TrimEnd() : name) + suffix;
    }
}
