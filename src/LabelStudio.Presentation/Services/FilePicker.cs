using Microsoft.Win32;

namespace LabelStudio.Presentation.Services;

/// <summary>Filtro de arquivos para as janelas de abrir e salvar.</summary>
/// <param name="Description">Nome do tipo de arquivo.</param>
/// <param name="Extension">Extensão principal, a que o arquivo gravado recebe.</param>
public sealed record FileFilter(string Description, string Extension)
{
    /// <summary>Outras extensões aceitas ao abrir, no mesmo filtro.</summary>
    public IReadOnlyList<string> OtherExtensions { get; init; } = [];

    public override string ToString()
    {
        var patterns = string.Join(';', OtherExtensions.Prepend(Extension).Select(extension => "*" + extension));
        return $"{Description} ({patterns})|{patterns}";
    }
}

/// <summary>Escolha de arquivos e pastas pelo usuário. Todos os métodos devolvem nulo quando ele cancela.</summary>
public interface IFilePicker
{
    string? PickFileToOpen(string title, params FileFilter[] filters);

    string? PickFileToSave(string title, string suggestedName, FileFilter filter, string? directory = null);

    string? PickFolder(string title, string? initialDirectory = null);
}

/// <summary>Janelas de arquivo do próprio Windows.</summary>
public sealed class FilePicker : IFilePicker
{
    public string? PickFileToOpen(string title, params FileFilter[] filters)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = string.Join('|', filters.Select(filter => filter.ToString())) };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickFileToSave(string title, string suggestedName, FileFilter filter, string? directory = null)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var dialog = new SaveFileDialog
        {
            Title = title,
            FileName = ToFileName(suggestedName),
            DefaultExt = filter.Extension,
            Filter = filter.ToString(),
            InitialDirectory = directory ?? string.Empty,
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? PickFolder(string title, string? initialDirectory = null)
    {
        var dialog = new OpenFolderDialog { Title = title, InitialDirectory = initialDirectory ?? string.Empty };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    /// <summary>Troca os caracteres que o Windows não aceita em nomes de arquivo.</summary>
    public static string ToFileName(string text)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var name = string.Concat(text.Select(character => invalid.Contains(character) ? '-' : character)).Trim(' ', '.');
        return name.Length > 0 ? name : "etiqueta";
    }
}
