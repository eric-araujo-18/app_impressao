using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Entities;

/// <summary>
/// Elemento posicionado na etiqueta. Medidas em milímetros, no sentido de leitura, a partir do canto superior esquerdo.
/// </summary>
public sealed class LabelElement
{
    public const string DefaultFontFamily = "Arial";
    public const double MinSizeMm = 1;
    public const double MinLineThicknessMm = 0.125;
    public const double MinFontSizePt = 4;
    public const double MaxFontSizePt = 200;

    public Guid Id { get; set; } = Guid.NewGuid();

    public int LabelTemplateId { get; set; }

    public ElementKind Kind { get; set; }

    public double XMm { get; set; }

    public double YMm { get; set; }

    public double WidthMm { get; set; } = 20;

    public double HeightMm { get; set; } = 5;

    /// <summary>Ordem de sobreposição; valores maiores ficam por cima.</summary>
    public int ZIndex { get; set; }

    public bool IsVisible { get; set; } = true;

    // Texto

    public string FontFamily { get; set; } = DefaultFontFamily;

    public double FontSizePt { get; set; } = 8;

    public bool IsBold { get; set; }

    public bool IsItalic { get; set; }

    public TextAlignment Alignment { get; set; } = TextAlignment.Left;

    public ElementHighlight Highlight { get; set; } = ElementHighlight.None;

    /// <summary>Espaço adicional entre letras, em pontos tipográficos.</summary>
    public double LetterSpacingPt { get; set; }

    /// <summary>Multiplicador da distância entre linhas.</summary>
    public double LineSpacing { get; set; } = 1;

    /// <summary>Reduz a fonte automaticamente quando o texto não cabe na caixa.</summary>
    public bool AutoShrink { get; set; } = true;

    /// <summary>Texto colocado antes do valor, como "Tam.: " ou "R$ ".</summary>
    public string Prefix { get; set; } = string.Empty;

    /// <summary>Conteúdo do elemento de texto livre.</summary>
    public string Text { get; set; } = string.Empty;

    // Código de barras

    public BarcodeSymbology Symbology { get; set; } = BarcodeSymbology.Automatic;

    public BarcodeDataSource BarcodeSource { get; set; } = BarcodeDataSource.BarcodeField;

    /// <summary>Exibe os números abaixo das barras.</summary>
    public bool ShowBarcodeText { get; set; } = true;

    /// <summary>Largura da barra mais fina, em milímetros; nulo escolhe automaticamente a maior que couber.</summary>
    public double? BarcodeModuleMm { get; set; }

    // Formas

    /// <summary>Espessura do traço de molduras, em milímetros.</summary>
    public double StrokeMm { get; set; } = 0.25;

    public RectMm Bounds
    {
        get => new(XMm, YMm, WidthMm, HeightMm);
        set
        {
            XMm = value.X;
            YMm = value.Y;
            WidthMm = value.Width;
            HeightMm = value.Height;
        }
    }

    /// <summary>Menor lado permitido; linhas podem ter a espessura de um único ponto de impressão.</summary>
    public double MinimumSideMm => Kind == ElementKind.Line ? MinLineThicknessMm : MinSizeMm;

    /// <summary>Reposiciona e, se necessário, reduz o elemento para que fique inteiro dentro da etiqueta.</summary>
    public void KeepInside(SizeMm labelSize) => Bounds = Bounds.FitInside(RectMm.FromSize(labelSize));

    /// <summary>Cópia com o mesmo identificador, usada em documentos, desfazer e refazer.</summary>
    public LabelElement Clone() => (LabelElement)MemberwiseClone();

    /// <summary>Cópia com identificador novo, usada ao duplicar elementos e modelos.</summary>
    public LabelElement CloneAsNew()
    {
        var copy = Clone();
        copy.Id = Guid.NewGuid();
        copy.LabelTemplateId = 0;
        return copy;
    }
}
