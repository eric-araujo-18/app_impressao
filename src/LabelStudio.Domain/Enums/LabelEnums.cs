namespace LabelStudio.Domain.Enums;

/// <summary>Alinhamento horizontal do conteúdo dentro da caixa do elemento.</summary>
public enum TextAlignment
{
    Left = 0,
    Center = 1,
    Right = 2,
}

/// <summary>Destaque visual adequado à impressão térmica, que só possui preto e branco.</summary>
public enum ElementHighlight
{
    None = 0,

    /// <summary>Moldura ao redor do texto.</summary>
    Box = 1,

    /// <summary>Texto branco sobre fundo preto.</summary>
    Inverted = 2,
}

/// <summary>Giro do conteúdo em relação ao sentido de saída do papel, no sentido horário.</summary>
public enum LabelOrientation
{
    Normal = 0,
    Rotated90 = 90,
    Rotated180 = 180,
    Rotated270 = 270,
}

/// <summary>Como as etiquetas de uma composição ficam dispostas no material.</summary>
public enum LabelArrangement
{
    SideBySide = 0,
    Stacked = 1,
}

/// <summary>Relação entre etiquetas empilhadas e os espaçamentos (gaps) físicos do rolo.</summary>
public enum StackedFeed
{
    /// <summary>Cada etiqueta é um adesivo separado no rolo; a impressora avança até o próximo gap entre elas.</summary>
    OneFormPerLabel = 0,

    /// <summary>Todas as etiquetas ficam no mesmo adesivo ou tag, sem gap entre elas.</summary>
    SingleForm = 1,
}

/// <summary>Define se as posições da composição repetem o mesmo conteúdo.</summary>
public enum ContentMode
{
    Repeat = 0,
    Individual = 1,
}

/// <summary>Unidade usada apenas para exibição; internamente tudo é armazenado em milímetros.</summary>
public enum LengthUnit
{
    Millimeter = 0,
    Centimeter = 1,
    Inch = 2,
}

/// <summary>Tema visual do aplicativo.</summary>
public enum AppTheme
{
    System = 0,
    Light = 1,
    Dark = 2,
}
