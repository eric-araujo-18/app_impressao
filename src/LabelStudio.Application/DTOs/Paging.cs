namespace LabelStudio.Application.DTOs;

/// <param name="Index">Página, a partir de zero.</param>
/// <param name="Size">Registros por página.</param>
public sealed record PageRequest(int Index = 0, int Size = PageRequest.DefaultSize)
{
    public const int DefaultSize = 50;

    /// <summary>Uma página com tudo, para exportações e relatórios.</summary>
    public static PageRequest All { get; } = new(0, int.MaxValue);

    public int Skip => Index * Size;
}

/// <summary>Parte de uma lista longa.</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount);
