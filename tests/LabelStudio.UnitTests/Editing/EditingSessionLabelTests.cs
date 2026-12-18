using LabelStudio.Application.Editing;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Editing;

public sealed class EditingSessionLabelTests
{
    private readonly LabelEditingSession _session = new(new ManualClock());

    public EditingSessionLabelTests() => _session.Load(Documents.Simple());

    [Fact]
    public void Mudar_o_tamanho_adapta_posicoes_e_fontes()
    {
        _session.SetMargins(Margins.Uniform(0));
        _session.SetLabelSize(new SizeMm(100, 60), scaleElements: true);
        var price = _session.Document.Elements.Single(element => element.Kind == ElementKind.Price);
        Assert.Equal(new RectMm(4, 16, 92, 16), price.Bounds);
        Assert.Equal(32, price.FontSizePt);
    }

    [Fact]
    public void Sem_adaptar_os_elementos_apenas_continuam_dentro_da_etiqueta()
    {
        _session.SetLabelSize(new SizeMm(40, 20), scaleElements: false);
        var label = RectMm.FromSize(_session.Document.DesignSize);
        Assert.All(_session.Document.Elements, element => Assert.True(label.Contains(element.Bounds)));
        Assert.Equal(16, _session.Document.Elements[1].FontSizePt);
    }

    [Fact]
    public void Girar_troca_os_lados_da_area_de_desenho()
    {
        _session.SetOrientation(LabelOrientation.Rotated90, scaleElements: true);
        Assert.Equal(new SizeMm(50, 30), _session.Document.LabelSize);
        Assert.Equal(new SizeMm(30, 50), _session.Document.DesignSize);
        var label = RectMm.FromSize(_session.Document.DesignSize);
        Assert.All(_session.Document.Elements, element => Assert.True(label.Contains(element.Bounds)));
    }

    [Fact]
    public void Margens_diminuem_quando_a_etiqueta_fica_pequena_demais_para_elas()
    {
        _session.SetMargins(Margins.Uniform(10));
        _session.SetLabelSize(new SizeMm(20, 10), scaleElements: true);
        var area = _session.Document.Margins.GetContentArea(_session.Document.DesignSize);
        Assert.True(area is { Width: > 0, Height: > 0 });
    }

    [Fact]
    public void Etiquetas_diferentes_ganham_uma_entrada_por_posicao()
    {
        _session.UpdateComposition(composition => composition with { Count = 3, ContentMode = ContentMode.Individual });
        Assert.Equal(3, _session.Document.Contents.Count);
        Assert.Equal(Documents.Shirt.ProductName, _session.Document.Contents[0].ProductName);
        Assert.True(_session.Document.Contents[2].IsProductEmpty);

        _session.UpdateComposition(composition => composition with { Count = 2 });
        Assert.Equal(2, _session.Document.Contents.Count);
    }

    [Fact]
    public void Posicoes_vazias_no_fim_nao_sao_impressas()
    {
        _session.UpdateComposition(composition => composition with { Count = 3, ContentMode = ContentMode.Individual });
        _session.ActivateContent(1);
        _session.UpdateActiveContent(_ => Documents.Pants);
        Assert.Equal(2, _session.PrintableDocument.Contents.Count);
        Assert.Equal(2, _session.PrintableDocument.LabelsPerCopy);
        Assert.Equal(3, _session.Document.Contents.Count);
    }

    [Fact]
    public void Um_produto_preenche_a_etiqueta_ativa()
    {
        _session.UpdateComposition(composition => composition with { Count = 2, ContentMode = ContentMode.Individual });
        _session.ActivateContent(1);
        _session.FillWith([Documents.Pants], append: false);
        Assert.Equal([Documents.Shirt.ProductName, Documents.Pants.ProductName], _session.Document.Contents.Select(content => content.ProductName));
    }

    [Fact]
    public void Varios_produtos_passam_para_etiquetas_diferentes_mantendo_a_loja()
    {
        _session.SetStoreName("Loja Sol");
        _session.FillWith([Documents.Shirt, Documents.Shirt, Documents.Pants], append: false);
        Assert.Equal(ContentMode.Individual, _session.Document.Composition.ContentMode);
        Assert.Equal(3, _session.Document.Contents.Count);
        Assert.All(_session.Document.Contents, content => Assert.Equal("Loja Sol", content.StoreName));
    }

    [Fact]
    public void Pedido_troca_todas_as_etiquetas_mesmo_quando_e_uma_so()
    {
        _session.SetStoreName("Loja Sol");
        _session.FillWith([Documents.Shirt, Documents.Shirt, Documents.Pants], append: false);
        var design = _session.Document.Elements;

        _session.ReplaceContents([Documents.Pants]);

        Assert.Equal([Documents.Pants.ProductName], _session.Document.Contents.Select(content => content.ProductName));
        Assert.Equal(("Loja Sol", 1, 0), (_session.ActiveContent.StoreName, _session.PrintableDocument.LabelsPerCopy, _session.ActiveContentIndex));
        Assert.Equal(design, _session.Document.Elements);
        _session.Undo();
        Assert.Equal(3, _session.Document.Contents.Count);
    }

    [Fact]
    public void Acrescentar_produtos_mantem_os_que_ja_estavam()
    {
        _session.FillWith([Documents.Shirt, Documents.Pants], append: false);
        _session.FillWith([Documents.Pants], append: true);
        Assert.Equal(3, _session.Document.Contents.Count);
        Assert.Equal(2, _session.ActiveContentIndex);
    }

    [Fact]
    public void Remover_mover_e_duplicar_etiquetas()
    {
        _session.FillWith([Documents.Shirt, Documents.Pants], append: false);
        _session.DuplicateContent(1);
        Assert.Equal(3, _session.Document.Contents.Count);
        _session.MoveContent(0, 1);
        Assert.Equal(Documents.Pants.ProductName, _session.Document.Contents[0].ProductName);
        Assert.Equal(1, _session.ActiveContentIndex);
        _session.RemoveContent(1);
        Assert.DoesNotContain(_session.Document.Contents, content => content.ProductName == Documents.Shirt.ProductName);
    }

    [Fact]
    public void Limpar_campos_mantem_desenho_e_loja_e_pode_ser_desfeito()
    {
        _session.SetStoreName("Loja Sol");
        _session.ClearContents();
        Assert.True(_session.ActiveContent.IsProductEmpty);
        Assert.Equal("Loja Sol", _session.ActiveContent.StoreName);
        Assert.Equal(3, _session.Document.Elements.Count);
        _session.Undo();
        Assert.Equal(Documents.Shirt.ProductName, _session.ActiveContent.ProductName);
    }

    [Fact]
    public void Voltar_a_repetir_usa_a_primeira_etiqueta()
    {
        _session.FillWith([Documents.Shirt, Documents.Pants], append: false);
        _session.ActivateContent(1);
        _session.UpdateComposition(composition => composition with { ContentMode = ContentMode.Repeat });
        Assert.Equal(0, _session.ActiveContentIndex);
    }
}
