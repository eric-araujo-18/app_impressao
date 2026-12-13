namespace LabelStudio.Domain.Entities;

/// <summary>Preferência do aplicativo armazenada como par chave/valor.</summary>
public sealed class ApplicationSetting
{
    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;

    public DateTime UpdatedAtUtc { get; set; }
}
