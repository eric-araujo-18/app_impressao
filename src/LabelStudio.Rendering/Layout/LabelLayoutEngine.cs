using LabelStudio.Application.Interfaces.Barcodes;
using LabelStudio.Application.Interfaces.Rendering;
using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Rendering.Components;
using LabelStudio.Rendering.Fonts;

namespace LabelStudio.Rendering.Layout;

/// <summary>
/// Motor de layout. Posiciona tudo em pontos inteiros da impressora de destino; preview, imagem e comandos nativos apenas
/// consomem o resultado, por isso não há como o que se vê divergir do que se envia.
/// </summary>
public sealed class LabelLayoutEngine : ILabelLayoutEngine
{
    private readonly ElementLayouter _elements;

    public LabelLayoutEngine(FontProvider fonts, IBarcodeEncoder encoder)
    {
        var text = new TextComponent(new TextShaper(fonts));
        _elements = new ElementLayouter(text, new BarcodeComponent(text), encoder, fonts);
    }

    public LabelScene LayoutComposition(
        LabelDocument document,
        PrintResolution resolution,
        int compositionIndex = 0,
        bool includePlaceholders = false)
    {
        ArgumentNullException.ThrowIfNull(document);
        var session = new LayoutSession(_elements, document, resolution, includePlaceholders);
        var page = session.CreatePage(CompositionGeometry.GetComposition(document, compositionIndex), DotOffset.None);
        return new LabelScene(resolution, [page], session.GetIssues());
    }

    public LabelScene LayoutForms(LabelDocument document, PrintResolution resolution, DotOffset offset = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        var session = new LayoutSession(_elements, document, resolution, includePlaceholders: false);
        var pages = CompositionGeometry.GetForms(document).Select(form => session.CreatePage(form, offset)).ToList();
        return new LabelScene(resolution, pages, session.GetIssues());
    }
}

/// <summary>Estado de um layout: cada conteúdo é calculado uma vez e reaproveitado em todas as posições que o repetem.</summary>
internal sealed class LayoutSession(
    ElementLayouter elements,
    LabelDocument document,
    PrintResolution resolution,
    bool includePlaceholders)
{
    private readonly Dictionary<int, IReadOnlyList<SceneItem>> _itemsByContent = [];
    private readonly List<ValidationIssue> _issues = [];

    public ScenePage CreatePage(CompositionLayout layout, DotOffset offset)
    {
        var labels = new List<SceneLabel>(layout.Labels.Count);
        var items = new List<SceneItem>();
        foreach (var placement in layout.Labels)
        {
            var bounds = new DotRect(
                resolution.ToDots(placement.Bounds.X) + offset.X,
                resolution.ToDots(placement.Bounds.Y) + offset.Y,
                resolution.ToDots(document.LabelSize.Width),
                resolution.ToDots(document.LabelSize.Height));
            labels.Add(new SceneLabel(bounds, placement.Slot, placement.ContentIndex));
            if (placement.ContentIndex is { } contentIndex)
            {
                items.AddRange(GetItems(contentIndex).Select(item => item with
                {
                    Bounds = bounds.MapRotated(item.Bounds, document.Orientation),
                    Rotation = document.Orientation,
                }));
            }
        }

        return new ScenePage
        {
            // Com calibração para a direita a etiqueta física também está deslocada sob a cabeça: a página cresce junto.
            WidthDots = Math.Max(1, resolution.ToDots(layout.Size.Width) + Math.Max(0, offset.X)),
            HeightDots = Math.Max(1, resolution.ToDots(layout.Size.Height)),
            Size = layout.Size,
            CompositionIndex = layout.CompositionIndex,
            Labels = labels,
            Items = items,
        };
    }

    public IReadOnlyList<ValidationIssue> GetIssues() => _issues;

    private IReadOnlyList<SceneItem> GetItems(int contentIndex)
    {
        if (_itemsByContent.TryGetValue(contentIndex, out var cached))
        {
            return cached;
        }

        var problems = new List<ValidationIssue>();
        var items = document.Elements
            .Where(element => element.IsVisible)
            .SelectMany(element => elements.Layout(
                element,
                document.Contents[contentIndex],
                contentIndex,
                resolution,
                includePlaceholders,
                problems))
            .ToList();
        AddIssues(problems, contentIndex);
        _itemsByContent.Add(contentIndex, items);
        return items;
    }

    private void AddIssues(List<ValidationIssue> problems, int contentIndex)
    {
        var identifiesLabel = document.Composition.ContentMode == ContentMode.Individual && document.Contents.Count > 1;
        foreach (var problem in problems)
        {
            // A fonte ausente é a mesma em todas as etiquetas: basta avisar uma vez por elemento.
            if (problem.Code == "text.font.missing" && _issues.Exists(issue => issue.Code == problem.Code && issue.ElementId == problem.ElementId))
            {
                continue;
            }

            _issues.Add(problem with
            {
                ContentIndex = contentIndex,
                Message = identifiesLabel ? $"Etiqueta {contentIndex + 1}. {problem.Message}" : problem.Message,
            });
        }
    }
}
