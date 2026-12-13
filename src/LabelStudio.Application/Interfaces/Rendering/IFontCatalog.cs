namespace LabelStudio.Application.Interfaces.Rendering;

/// <summary>Fontes instaladas no computador.</summary>
public interface IFontCatalog
{
    IReadOnlyList<string> Families { get; }

    bool IsInstalled(string family);

    /// <summary>Devolve a própria fonte quando instalada ou a substituta que será usada no lugar dela.</summary>
    string Resolve(string family);
}
