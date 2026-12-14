using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Entities;

/// <summary>Modelo de etiqueta salvo: tudo que define a aparência, sem os dados dos produtos.</summary>
public sealed class LabelTemplate
{
    public const int NameMaxLength = 80;
    public const int DescriptionMaxLength = 200;

    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public double LabelWidthMm { get; set; } = 50;

    public double LabelHeightMm { get; set; } = 30;

    public double MarginLeftMm { get; set; } = 1.5;

    public double MarginTopMm { get; set; } = 1.5;

    public double MarginRightMm { get; set; } = 1.5;

    public double MarginBottomMm { get; set; } = 1.5;

    public LabelOrientation Orientation { get; set; } = LabelOrientation.Normal;

    public int LabelsPerComposition { get; set; } = 1;

    public LabelArrangement Arrangement { get; set; } = LabelArrangement.SideBySide;

    public double SpacingMm { get; set; } = 2;

    public double SideMarginMm { get; set; }

    public StackedFeed StackedFeed { get; set; } = StackedFeed.OneFormPerLabel;

    public ContentMode ContentMode { get; set; } = ContentMode.Repeat;

    /// <summary>Nome da loja sugerido ao abrir o modelo.</summary>
    public string DefaultStoreName { get; set; } = string.Empty;

    /// <summary>Velocidade preferida para este modelo, em pol./s; nulo usa a configuração da impressora.</summary>
    public int? PreferredSpeedIps { get; set; }

    /// <summary>Densidade preferida para este modelo; nulo usa a configuração da impressora.</summary>
    public int? PreferredDarkness { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public List<LabelElement> Elements { get; set; } = [];

    /// <summary>Cria o documento de impressão deste modelo com os conteúdos informados.</summary>
    public LabelDocument ToDocument(IReadOnlyList<LabelContent>? contents = null) => new()
    {
        Name = Name,
        LabelSize = new SizeMm(LabelWidthMm, LabelHeightMm),
        Margins = new Margins(MarginLeftMm, MarginTopMm, MarginRightMm, MarginBottomMm),
        Orientation = Orientation,
        Composition = new CompositionSettings
        {
            Count = LabelsPerComposition,
            Arrangement = Arrangement,
            SpacingMm = SpacingMm,
            SideMarginMm = SideMarginMm,
            StackedFeed = StackedFeed,
            ContentMode = ContentMode,
        },
        Elements = [.. Elements.OrderBy(element => element.ZIndex).Select(element => element.Clone())],
        Contents = contents is { Count: > 0 } ? [.. contents] : [LabelContent.Empty with { StoreName = DefaultStoreName }],
    };

    /// <summary>Copia para o modelo toda a aparência do documento, sem alterar nome nem datas.</summary>
    public void ApplyDocument(LabelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        LabelWidthMm = document.LabelSize.Width;
        LabelHeightMm = document.LabelSize.Height;
        MarginLeftMm = document.Margins.Left;
        MarginTopMm = document.Margins.Top;
        MarginRightMm = document.Margins.Right;
        MarginBottomMm = document.Margins.Bottom;
        Orientation = document.Orientation;
        LabelsPerComposition = document.Composition.Count;
        Arrangement = document.Composition.Arrangement;
        SpacingMm = document.Composition.SpacingMm;
        SideMarginMm = document.Composition.SideMarginMm;
        StackedFeed = document.Composition.StackedFeed;
        ContentMode = document.Composition.ContentMode;
        DefaultStoreName = document.Contents.Count > 0 ? document.Contents[0].StoreName : string.Empty;
        Elements = [.. document.Elements.Select((element, index) =>
        {
            var copy = element.Clone();
            copy.LabelTemplateId = Id;
            copy.ZIndex = index;
            return copy;
        })];
    }

    /// <summary>Cópia independente, pronta para ser gravada como um novo modelo.</summary>
    public LabelTemplate Duplicate(string newName)
    {
        var copy = (LabelTemplate)MemberwiseClone();
        copy.Id = 0;
        copy.Name = newName;
        copy.Elements = [.. Elements.Select(element => element.CloneAsNew())];
        return copy;
    }

    public override string ToString() => Name;
}
