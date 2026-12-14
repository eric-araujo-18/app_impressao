using LabelStudio.Application.Editing;
using LabelStudio.Desktop.Controls.Designer;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Desktop;

/// <summary>Arrastar, redimensionar e selecionar com o ponteiro. As posições são em milímetros e cada milímetro tem 4 unidades de tela.</summary>
public sealed class DesignerInteractionTests
{
    private const double Scale = 4;

    private static readonly RectMm NameBounds = new(5, 4, 20, 6);
    private static readonly RectMm PriceBounds = new(28, 14, 16, 8);

    private readonly LabelEditingSession _session = new(new ManualClock());
    private readonly DesignerInteraction _pointer;

    public DesignerInteractionTests()
    {
        _pointer = new DesignerInteraction(_session);
        Load(CreateDocument());
    }

    private LabelElement Name => Find(ElementKind.ProductName);

    private LabelElement Price => Find(ElementKind.Price);

    [Fact]
    public void Clicar_seleciona_e_avisa_qual_elemento_foi_escolhido()
    {
        var picked = 0;
        _pointer.ElementPicked += (_, _) => picked++;
        Click(30, 16);
        Assert.Equal([Price.Id], _session.SelectedIds);
        Assert.Equal(1, picked);
    }

    [Fact]
    public void Clicar_no_vazio_limpa_a_selecao()
    {
        Click(30, 16);
        Click(45, 28);
        Assert.Empty(_session.SelectedIds);
    }

    [Fact]
    public void Com_Shift_o_clique_acrescenta_e_retira()
    {
        Click(30, 16);
        Click(10, 6, toggles: true);
        Assert.Equal(2, _session.SelectedIds.Count);
        Click(30, 16, toggles: true);
        Assert.Equal([Name.Id], _session.SelectedIds);
    }

    [Fact]
    public void Clique_simples_em_um_dos_selecionados_fica_so_com_ele()
    {
        _session.Select([Name.Id, Price.Id]);
        Click(30, 16);
        Assert.Equal([Price.Id], _session.SelectedIds);
    }

    [Fact]
    public void Arrastar_move_tudo_o_que_esta_selecionado_em_uma_unica_etapa_de_desfazer()
    {
        _session.Select([Name.Id, Price.Id]);
        Drag((10, 6), (11, 7), (13, 9));
        Assert.Equal(new RectMm(8, 7, 20, 6), Name.Bounds);
        Assert.Equal(new RectMm(31, 17, 16, 8), Price.Bounds);

        _session.Undo();
        Assert.Equal(NameBounds, Name.Bounds);
        Assert.Equal(PriceBounds, Price.Bounds);
        Assert.False(_session.CanUndo);
    }

    [Fact]
    public void Um_tremor_da_mao_nao_e_um_arraste()
    {
        Drag((10, 6), (10.5, 6.2));
        Assert.Equal(NameBounds, Name.Bounds);
        Assert.False(_session.CanUndo);
    }

    [Fact]
    public void O_arraste_para_nas_bordas_da_etiqueta()
    {
        Drag((10, 6), (500, 500));
        Assert.Equal(new RectMm(30, 24, 20, 6), Name.Bounds);
        Drag((35, 27), (-500, -500));
        Assert.Equal(new RectMm(0, 0, 20, 6), Name.Bounds);
    }

    [Fact]
    public void O_elemento_encaixa_na_margem_e_mostra_a_guia()
    {
        Drag(ignoresGuides: false, (10, 6), (7.5, 6));
        Assert.Equal(2, Name.XMm);

        _pointer.Press(7, 6, toggles: false);
        _pointer.Drag(8, 6, ignoresGuides: false);
        Assert.Equal(2, Name.XMm);
        Assert.Equal(2, _pointer.GuideX);
        _pointer.Release();
        Assert.Null(_pointer.GuideX);
    }

    [Fact]
    public void Com_Alt_ou_sem_encaixe_o_elemento_fica_onde_foi_solto()
    {
        Drag(ignoresGuides: true, (10, 6), (7.4, 6));
        Assert.Equal(2.4, Name.XMm, 6);

        _session.Undo();
        _pointer.IsSnapEnabled = false;
        Drag(ignoresGuides: false, (10, 6), (7.4, 6));
        Assert.Equal(2.4, Name.XMm, 6);
    }

    [Fact]
    public void Desistir_do_arraste_devolve_tudo_ao_lugar()
    {
        _pointer.Press(10, 6, toggles: false);
        _pointer.Drag(20, 15, ignoresGuides: true);
        Assert.True(_pointer.IsChanging);
        Assert.True(_pointer.Cancel());
        Assert.Equal(NameBounds, Name.Bounds);
        Assert.False(_session.CanUndo);
        Assert.False(_pointer.Cancel());
    }

    [Fact]
    public void Pelo_canto_o_texto_cresce_junto_com_a_caixa()
    {
        _session.Select(Name.Id);
        Drag((25, 10), (35, 13));
        Assert.Equal(5, Name.XMm);
        Assert.Equal(30, Name.WidthMm, 1);
        Assert.Equal(9, Name.HeightMm, 1);
        Assert.Equal(12, Name.FontSizePt);
    }

    [Fact]
    public void Pelo_lado_muda_so_a_largura()
    {
        _session.Select(Name.Id);
        Drag((25, 7), (31, 20));
        Assert.Equal(new RectMm(5, 4, 26, 6), Name.Bounds);
        Assert.Equal(8, Name.FontSizePt);

        Drag((5, 7), (9, 7));
        Assert.Equal(new RectMm(9, 4, 22, 6), Name.Bounds);
    }

    [Fact]
    public void O_redimensionamento_nao_ultrapassa_a_etiqueta_nem_o_tamanho_minimo()
    {
        _session.Select(Price.Id);
        Drag((44, 18), (200, 18));
        Assert.Equal(50, Price.Bounds.Right, 6);
        Drag((50, 18), (-200, 18));
        Assert.Equal(28, Price.XMm);
        Assert.Equal(Price.MinimumSideMm, Price.WidthMm, 6);
    }

    [Fact]
    public void Uma_linha_so_tem_alcas_nas_pontas()
    {
        Load(CreateDocument(new LabelElement { Kind = ElementKind.Line, Bounds = new RectMm(5, 26, 30, 0.3) }));
        _session.Select(Find(ElementKind.Line).Id);
        Assert.Equal([ResizeHandle.Left, ResizeHandle.Right], _pointer.Handles.Select(handle => handle.Kind));
    }

    [Fact]
    public void Uma_linha_fina_pode_ser_escolhida_sem_pontaria()
    {
        Load(CreateDocument(new LabelElement { Kind = ElementKind.Line, Bounds = new RectMm(5, 26, 30, 0.3) }));
        Click(20, 26.9);
        Assert.Equal([Find(ElementKind.Line).Id], _session.SelectedIds);
    }

    [Fact]
    public void Elemento_pequeno_tem_uma_alca_e_o_miolo_continua_movendo()
    {
        Load(CreateDocument(Documents.Text(ElementKind.Size, new RectMm(5, 20, 4, 4))));
        _session.Select(Find(ElementKind.Size).Id);
        Assert.Equal(ResizeHandle.BottomRight, Assert.Single(_pointer.Handles).Kind);
        Assert.Equal(DesignerCursor.Move, _pointer.GetCursor(7, 22));
        Assert.Equal(DesignerCursor.ResizeDiagonalDown, _pointer.GetCursor(9, 24));
        Assert.Equal(DesignerCursor.Default, _pointer.GetCursor(40, 5));
    }

    [Fact]
    public void O_laco_seleciona_o_que_toca()
    {
        _pointer.Press(26, 2, toggles: false);
        _pointer.Drag(20, 12, ignoresGuides: false);
        Assert.Equal(new RectMm(20, 2, 6, 10), _pointer.Marquee);
        _pointer.Release();
        Assert.Equal([Name.Id], _session.SelectedIds);
        Assert.Null(_pointer.Marquee);
        Assert.False(_session.CanUndo);
    }

    [Fact]
    public void Moldura_so_entra_no_laco_quando_esta_inteira_nele()
    {
        Load(CreateDocument(new LabelElement { Kind = ElementKind.Frame, Bounds = new RectMm(2, 2, 46, 26) }));
        Lasso(0.5, 0.5, 26, 12);
        Assert.Equal([Name.Id], _session.SelectedIds);
        Lasso(0.5, 0.5, 49.5, 29.5);
        Assert.Equal(3, _session.SelectedIds.Count);
    }

    [Fact]
    public void O_interior_da_moldura_deixa_passar_o_clique()
    {
        Load(CreateDocument(new LabelElement { Kind = ElementKind.Frame, Bounds = new RectMm(2, 2, 46, 26) }));
        Click(30, 16);
        Assert.Equal([Price.Id], _session.SelectedIds);
        Click(2, 20);
        Assert.Equal([Find(ElementKind.Frame).Id], _session.SelectedIds);
    }

    [Fact]
    public void Clicar_em_outra_etiqueta_a_torna_ativa()
    {
        var composition = new CompositionSettings { Count = 2, SpacingMm = 2, ContentMode = ContentMode.Individual };
        Load(CreateDocument() with { Composition = composition, Contents = [Documents.Shirt, Documents.Pants] });
        Click(52 + 30, 16);
        Assert.Equal(1, _session.ActiveContentIndex);
        Assert.Equal(1, _pointer.ActiveLabel?.Slot);
        Assert.Equal([Price.Id], _session.SelectedIds);
    }

    [Fact]
    public void Com_etiquetas_iguais_as_alcas_aparecem_na_que_foi_clicada()
    {
        Load(CreateDocument() with { Composition = new CompositionSettings { Count = 2, SpacingMm = 2 } });
        Click(52 + 30, 16);
        Assert.Equal(1, _pointer.ActiveLabel?.Slot);
        Assert.All(_pointer.Handles, handle => Assert.True(handle.X > 52));
    }

    [Fact]
    public void Dois_cliques_pedem_a_edicao_do_conteudo()
    {
        LabelElement? activated = null;
        _pointer.ElementActivated += (_, element) => activated = element;
        _pointer.Activate(10, 6);
        Assert.Equal(Name.Id, activated?.Id);
    }

    [Fact]
    public void O_menu_de_contexto_preserva_a_selecao_multipla()
    {
        _session.Select([Name.Id, Price.Id]);
        _pointer.PickForMenu(30, 16);
        Assert.Equal(2, _session.SelectedIds.Count);
        _pointer.PickForMenu(45, 28);
        Assert.Empty(_session.SelectedIds);
    }

    [Fact]
    public void Na_etiqueta_girada_o_arraste_segue_o_sentido_de_leitura()
    {
        Load(CreateDocument() with { LabelSize = new SizeMm(30, 50), Orientation = LabelOrientation.Rotated90 });
        Assert.Equal(new SizeMm(50, 30), _session.Document.DesignSize);
        Drag((10, 6), (13, 9));
        Assert.Equal(new RectMm(8, 7, 20, 6), Name.Bounds);
    }

    private static LabelDocument CreateDocument(params LabelElement[] others) => new()
    {
        LabelSize = new SizeMm(50, 30),
        Margins = Margins.Uniform(2),
        Elements =
        [
            Documents.Text(ElementKind.ProductName, NameBounds),
            Documents.Text(ElementKind.Price, PriceBounds),
            .. others,
        ],
        Contents = [Documents.Shirt],
    };

    private void Load(LabelDocument document)
    {
        _session.Load(document);
        _pointer.Update(DesignerLayout.Create(_session.Document, 0, isUpright: true), Scale);
    }

    private LabelElement Find(ElementKind kind) => _session.Document.Elements.Single(element => element.Kind == kind);

    private void Click(double x, double y, bool toggles = false)
    {
        _pointer.Press(x, y, toggles);
        _pointer.Release();
    }

    private void Lasso(double left, double top, double right, double bottom)
    {
        _pointer.Press(left, top, toggles: false);
        _pointer.Drag(right, bottom, ignoresGuides: false);
        _pointer.Release();
    }

    private void Drag(params (double X, double Y)[] path) => Drag(ignoresGuides: true, path);

    private void Drag(bool ignoresGuides, params (double X, double Y)[] path)
    {
        _pointer.Press(path[0].X, path[0].Y, toggles: false);
        foreach (var (x, y) in path[1..])
        {
            _pointer.Drag(x, y, ignoresGuides);
        }

        _pointer.Release();
    }
}
