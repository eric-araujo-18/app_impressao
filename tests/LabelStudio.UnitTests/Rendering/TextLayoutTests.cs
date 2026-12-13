using LabelStudio.Application.Scenes;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Rendering;

public sealed class TextLayoutTests
{
    private static readonly RectMm Box = new(5, 5, 40, 8);

    private static (SceneText Text, IReadOnlyList<ValidationIssue> Issues) Layout(LabelElement element, string value)
    {
        var document = Documents.Simple(null, new LabelContent { ProductName = value }) with { Elements = [element] };
        var scene = Engine.Layout.LayoutComposition(document, PrintResolution.Dpi203);
        return (scene.Pages[0].Items.OfType<SceneText>().Single(), scene.Issues);
    }

    private static LabelElement CreateName(double fontSize = 10, TextAlignment alignment = TextAlignment.Left) =>
        Documents.Text(ElementKind.ProductName, Box, fontSize, alignment);

    [Fact]
    public void Alinhamentos_usam_a_largura_toda_da_caixa()
    {
        var left = Layout(CreateName(), "Camiseta").Text.Lines[0];
        var center = Layout(CreateName(alignment: TextAlignment.Center), "Camiseta").Text.Lines[0];
        var right = Layout(CreateName(alignment: TextAlignment.Right), "Camiseta").Text.Lines[0];

        Assert.Equal(0, left.X, 6);
        Assert.Equal((320 - center.Width) / 2, center.X, 6);
        Assert.Equal(320 - right.Width, right.X, 6);
    }

    [Fact]
    public void Corpo_da_fonte_tem_o_tamanho_fisico_correto()
    {
        // A altura das maiúsculas da Arial é 0,716 do corpo: 20 pt = 7,06 mm, e as maiúsculas medem 5,05 mm.
        var element = Documents.Text(ElementKind.ProductName, new RectMm(2, 2, 46, 12), 20);
        var document = Documents.Simple(null, new LabelContent { ProductName = "H" }) with { Elements = [element] };
        foreach (var resolution in new[] { PrintResolution.Dpi203, PrintResolution.Dpi300 })
        {
            var ink = Engine.Render(document, resolution).GetInkBounds();
            Assert.InRange(resolution.ToMillimeters(ink.Height), 4.85, 5.25);
        }
    }

    [Fact]
    public void Texto_longo_quebra_entre_palavras()
    {
        var element = CreateName(7);
        element.AutoShrink = false;
        var lines = Layout(element, "Camiseta manga longa feminina estampada").Text.Lines;
        Assert.Equal(2, lines.Count);
        Assert.Equal("Camiseta manga longa feminina estampada", string.Join(' ', lines.Select(line => line.Text)));
        Assert.True(lines[1].Baseline > lines[0].Baseline);
    }

    [Fact]
    public void Reducao_automatica_mantem_o_texto_inteiro_e_avisa()
    {
        var (text, issues) = Layout(CreateName(24), "Camiseta manga longa feminina");
        Assert.Equal("Camiseta manga longa feminina", string.Join(' ', text.Lines.Select(line => line.Text)));
        Assert.True(text.EffectiveFontSizePt < 24);
        Assert.Equal(IssueSeverity.Info, Assert.Single(issues, issue => issue.Code == "text.shrunk").Severity);
    }

    [Fact]
    public void Sem_reducao_automatica_o_excesso_e_cortado_com_reticencias_e_aviso()
    {
        var element = CreateName(14);
        element.AutoShrink = false;
        var (text, issues) = Layout(element, "Camiseta manga longa feminina estampada colorida");
        Assert.EndsWith("…", text.Lines[^1].Text, StringComparison.Ordinal);
        Assert.True(text.Lines[^1].Width <= 321);
        Assert.Contains(issues, issue => issue.Code == "text.truncated" && issue.Severity == IssueSeverity.Warning);
    }

    [Fact]
    public void Texto_nunca_sai_da_caixa_do_elemento()
    {
        foreach (var size in new[] { 6d, 12, 30, 72 })
        {
            var document = Documents.Simple(null, new LabelContent { ProductName = "Ação Ágil yjpqg ÇÃÉ" }) with { Elements = [CreateName(size)] };
            var ink = Engine.Render(document).GetInkBounds();
            Assert.True(new DotRect(40, 40, 320, 64).Contains(ink), $"Fonte {size}: {ink}");
        }
    }

    [Fact]
    public void Destaque_invertido_preenche_o_fundo()
    {
        var element = CreateName(12, TextAlignment.Center);
        element.Highlight = ElementHighlight.Inverted;
        var document = Documents.Simple(null, new LabelContent { ProductName = "OFERTA" }) with { Elements = [element] };
        var bitmap = Engine.Render(document);
        Assert.Equal(new DotRect(40, 40, 320, 64), bitmap.GetInkBounds());
        Assert.True(bitmap[41, 41]);
        Assert.InRange(bitmap.CountBlackDots(), 320 * 64 / 2, (320 * 64) - 1);
    }

    [Fact]
    public void Destaque_com_moldura_desenha_o_contorno_na_borda_da_caixa()
    {
        var element = CreateName(10);
        element.Highlight = ElementHighlight.Box;
        element.StrokeMm = 0.5;
        var document = Documents.Simple(null, new LabelContent { ProductName = "x" }) with { Elements = [element] };
        var bitmap = Engine.Render(document);
        Assert.Equal(new DotRect(40, 40, 320, 64), bitmap.GetInkBounds());
        Assert.True(bitmap[43, 43]);
        Assert.False(bitmap[45, 45]);
    }

    [Fact]
    public void Negrito_usa_mais_tinta_que_o_normal()
    {
        var regular = CreateName(14);
        var bold = CreateName(14);
        bold.IsBold = true;
        var content = new LabelContent { ProductName = "Camiseta" };
        var regularInk = Engine.Render(Documents.Simple(null, content) with { Elements = [regular] }).CountBlackDots();
        var boldInk = Engine.Render(Documents.Simple(null, content) with { Elements = [bold] }).CountBlackDots();
        Assert.True(boldInk > regularInk * 1.15);
    }

    [Fact]
    public void Fonte_ausente_e_substituida_com_aviso()
    {
        var element = CreateName();
        element.FontFamily = "Fonte Que Não Existe";
        var (text, issues) = Layout(element, "Camiseta");
        Assert.NotEmpty(text.Lines);
        Assert.Contains(issues, issue => issue.Code == "text.font.missing");
    }

    [Fact]
    public void Prefixo_acompanha_o_valor_e_some_quando_o_campo_esta_vazio()
    {
        var element = Documents.Text(ElementKind.Price, Box);
        element.Prefix = "R$ ";
        var filled = Documents.Simple(null, new LabelContent { Price = 1234.5m }) with { Elements = [element] };
        var text = Engine.Layout.LayoutComposition(filled, PrintResolution.Dpi203).Pages[0].Items.OfType<SceneText>().Single();
        Assert.Equal("R$ 1.234,50", text.Lines[0].Text);

        var empty = filled with { Contents = [LabelContent.Empty] };
        Assert.Empty(Engine.Layout.LayoutComposition(empty, PrintResolution.Dpi203).Pages[0].Items);
    }
}
