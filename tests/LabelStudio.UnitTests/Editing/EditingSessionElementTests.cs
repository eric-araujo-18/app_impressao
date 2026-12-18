using LabelStudio.Application.Editing;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Editing;

public sealed class EditingSessionElementTests
{
    private readonly ManualClock _clock = new();
    private readonly LabelEditingSession _session;

    public EditingSessionElementTests()
    {
        _session = new LabelEditingSession(_clock);
        _session.Load(Documents.Simple());
    }

    private LabelElement Name => Find(ElementKind.ProductName);

    private LabelElement Price => Find(ElementKind.Price);

    private LabelElement Find(ElementKind kind) => _session.Document.Elements.Single(element => element.Kind == kind);

    [Fact]
    public void Desativar_um_campo_preserva_a_formatacao_para_quando_voltar()
    {
        var before = Price;
        _session.SetFieldActive(ElementKind.Price, isActive: false);
        Assert.False(_session.IsFieldActive(ElementKind.Price));

        _session.SetFieldActive(ElementKind.Price, isActive: true);
        Assert.Equal(before.Bounds, Price.Bounds);
        Assert.Equal(before.FontSizePt, Price.FontSizePt);
    }

    [Fact]
    public void Ativar_um_campo_novo_cria_o_elemento_dentro_da_etiqueta_e_o_seleciona()
    {
        _session.SetFieldActive(ElementKind.Color, isActive: true);
        var color = Find(ElementKind.Color);
        Assert.True(RectMm.FromSize(_session.Document.DesignSize).Contains(color.Bounds));
        Assert.Equal([color.Id], _session.SelectedIds);
    }

    [Fact]
    public void Campo_sem_espaco_livre_e_avisado()
    {
        Assert.False(_session.SetFieldActive(ElementKind.StoreName, isActive: true));
        _session.SetLabelSize(new SizeMm(50, 60), scaleElements: false);
        Assert.True(_session.SetFieldActive(ElementKind.Size, isActive: true));
    }

    [Theory]
    [InlineData(-100, -100, 0, 0)]
    [InlineData(100, 100, 4, 25)]
    public void Arrastar_para_fora_para_na_borda(double deltaX, double deltaY, double expectedX, double expectedY)
    {
        _session.Select(Name.Id);
        _session.MoveSelection(deltaX, deltaY);
        Assert.Equal(expectedX, Name.XMm, 3);
        Assert.Equal(expectedY, Name.YMm, 3);
    }

    [Fact]
    public void Selecao_multipla_move_como_bloco_sem_perder_as_distancias()
    {
        _session.Select(Name.Id, Price.Id);
        var distance = Price.YMm - Name.YMm;
        _session.MoveSelection(0, 500);
        Assert.Equal(distance, Price.YMm - Name.YMm, 3);
        Assert.Equal(30, Price.Bounds.Bottom, 3);
    }

    [Fact]
    public void Nenhuma_alteracao_deixa_o_elemento_maior_que_a_etiqueta()
    {
        _session.Select(Name.Id);
        _session.UpdateSelection(element =>
        {
            element.WidthMm = 400;
            element.HeightMm = -3;
            element.XMm = 80;
        });
        Assert.True(RectMm.FromSize(_session.Document.DesignSize).Contains(Name.Bounds));
        Assert.Equal(LabelElement.MinSizeMm, Name.HeightMm);
    }

    [Fact]
    public void Excluir_um_campo_de_dados_apenas_o_desativa()
    {
        _session.Select(Price.Id);
        _session.DeleteSelection();
        Assert.False(Price.IsVisible);
        Assert.Empty(_session.SelectedIds);
    }

    [Fact]
    public void Excluir_uma_copia_ou_um_texto_livre_remove_o_elemento()
    {
        _session.Select(Price.Id);
        _session.DuplicateSelection();
        Assert.Equal(2, _session.Document.Elements.Count(element => element.Kind == ElementKind.Price));
        _session.DeleteSelection();
        Assert.True(Price.IsVisible);

        _session.AddElement(ElementKind.StaticText);
        _session.DeleteSelection();
        Assert.DoesNotContain(_session.Document.Elements, element => element.Kind == ElementKind.StaticText);
    }

    [Fact]
    public void Um_elemento_alinha_as_margens_e_varios_alinham_entre_si()
    {
        _session.Select(Name.Id);
        _session.UpdateSelection(element => element.WidthMm = 10);
        _session.AlignSelection(AlignmentEdge.Right);
        Assert.Equal(48.5, Name.Bounds.Right, 3);

        _session.Select(Name.Id, Price.Id);
        _session.AlignSelection(AlignmentEdge.Left);
        Assert.Equal(2, Name.XMm, 3);
    }

    [Fact]
    public void Distribuir_sem_selecao_usa_todos_os_campos_com_espacos_iguais()
    {
        _session.Select();
        _session.DistributeSelection(DistributionAxis.Vertical);
        var boxes = _session.Document.Elements.Select(element => element.Bounds).OrderBy(box => box.Y).ToList();
        Assert.Equal(1.5, boxes[0].Y, 2);
        Assert.Equal(28.5, boxes[^1].Bottom, 2);
        Assert.Equal(boxes[1].Y - boxes[0].Bottom, boxes[2].Y - boxes[1].Bottom, 1);
    }

    [Fact]
    public void Ordem_de_sobreposicao_acompanha_os_comandos()
    {
        _session.Select(Name.Id);
        _session.BringSelectionToFront();
        Assert.Equal(Name.Id, _session.Document.Elements[^1].Id);
        _session.SendSelectionToBack();
        Assert.Equal(Name.Id, _session.Document.Elements[0].Id);
    }

    [Fact]
    public void Selecao_circular_passa_por_todos_os_elementos_visiveis()
    {
        _session.SelectNext(1);
        Assert.Equal([Name.Id], _session.SelectedIds);
        _session.SelectNext(-1);
        Assert.Equal([_session.Document.Elements[^1].Id], _session.SelectedIds);
        _session.SelectNext(1);
        Assert.Equal([Name.Id], _session.SelectedIds);
    }

    [Fact]
    public void Documentos_publicados_nao_sao_alterados_depois()
    {
        var published = _session.Document;
        var bounds = published.Elements[0].Bounds;
        _session.Select(Name.Id);
        _session.MoveSelection(1, 1);
        Assert.Equal(bounds, published.Elements[0].Bounds);
        Assert.NotEqual(bounds, Name.Bounds);
    }

    [Theory]
    [InlineData(50, 30)]
    [InlineData(33, 22)]
    [InlineData(100, 150)]
    [InlineData(25, 15)]
    public void Organizacao_automatica_nao_sobrepoe_nem_ultrapassa(double width, double height)
    {
        _session.SetLabelSize(new SizeMm(width, height), scaleElements: true);
        foreach (var kind in ElementKindExtensions.DataFields)
        {
            _session.SetFieldActive(kind, isActive: true);
        }

        _session.ArrangeAutomatically();
        var boxes = _session.Document.Elements.Select(element => element.Bounds).ToList();
        var label = RectMm.FromSize(_session.Document.DesignSize);
        Assert.Equal(ElementKindExtensions.DataFields.Count, boxes.Count);
        Assert.All(boxes, box => Assert.True(label.Contains(box)));
        for (var first = 0; first < boxes.Count; first++)
        {
            for (var second = first + 1; second < boxes.Count; second++)
            {
                var overlap = Math.Min(boxes[first].Bottom, boxes[second].Bottom) - Math.Max(boxes[first].Y, boxes[second].Y);
                Assert.True(!boxes[first].Intersects(boxes[second]) || overlap < 0.02, $"{boxes[first]} e {boxes[second]}");
            }
        }
    }
}
