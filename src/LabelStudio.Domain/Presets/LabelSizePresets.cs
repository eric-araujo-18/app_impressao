using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Presets;

/// <summary>Tamanho de etiqueta usual no mercado, com o número de colunas do rolo.</summary>
/// <param name="Size">Tamanho de cada etiqueta.</param>
/// <param name="Columns">Etiquetas lado a lado no rolo.</param>
/// <param name="Usage">Uso mais comum.</param>
public sealed record LabelSizePreset(SizeMm Size, int Columns, string Usage)
{
    public string DisplayName
    {
        get
        {
            var columns = Columns == 1 ? "1 coluna" : $"{Columns} colunas";
            return $"{MeasurementText.Size(Size.Width, Size.Height)} · {columns}";
        }
    }
}

/// <summary>Tamanhos oferecidos no editor. Todos cabem na largura útil de 106 mm da Elgin L42 Pro Full a 300 dpi.</summary>
public static class LabelSizePresets
{
    /// <summary>Espaço entre colunas considerado nos tamanhos predefinidos.</summary>
    public const double ColumnSpacingMm = 2;

    public static IReadOnlyList<LabelSizePreset> All { get; } =
    [
        new(new SizeMm(33, 22), 3, "Produtos pequenos e código de barras"),
        new(new SizeMm(34, 23), 3, "Preço e código de barras"),
        new(new SizeMm(40, 25), 2, "Preço e gôndola"),
        new(new SizeMm(40, 40), 2, "Identificação de produtos"),
        new(new SizeMm(40, 60), 2, "Roupas e acessórios"),
        new(new SizeMm(50, 25), 2, "Preço"),
        new(new SizeMm(50, 30), 2, "Preço e código de barras"),
        new(new SizeMm(50, 80), 2, "Tags de roupas"),
        new(new SizeMm(50, 30), 1, "Uso geral"),
        new(new SizeMm(60, 40), 1, "Identificação e estoque"),
        new(new SizeMm(80, 40), 1, "Gôndola e prateleira"),
        new(new SizeMm(100, 30), 1, "Gôndola"),
        new(new SizeMm(100, 50), 1, "Promoções e caixas"),
        new(new SizeMm(100, 80), 1, "Caixas e volumes"),
        new(new SizeMm(100, 150), 1, "Envio e logística"),
    ];
}
