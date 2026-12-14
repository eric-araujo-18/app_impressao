using LabelStudio.Application.Editing;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Editing;

public sealed class EditingSessionHistoryTests
{
    private readonly ManualClock _clock = new();
    private readonly LabelEditingSession _session;

    public EditingSessionHistoryTests()
    {
        _session = new LabelEditingSession(_clock);
        _session.Load(Documents.Simple());
    }

    private void Type(string text)
    {
        foreach (var length in Enumerable.Range(1, text.Length))
        {
            _session.UpdateActiveContent(content => content with { ProductName = text[..length] }, "ProductName");
            _clock.Advance(TimeSpan.FromMilliseconds(120));
        }
    }

    [Fact]
    public void Digitacao_continua_e_uma_unica_etapa()
    {
        Type("Vestido");
        _session.Undo();
        Assert.Equal(Documents.Shirt.ProductName, _session.ActiveContent.ProductName);
        Assert.False(_session.CanUndo);
        _session.Redo();
        Assert.Equal("Vestido", _session.ActiveContent.ProductName);
    }

    [Fact]
    public void Pausa_na_digitacao_comeca_outra_etapa()
    {
        Type("Vestido");
        _clock.Advance(TimeSpan.FromSeconds(5));
        Type("Saia");
        _session.Undo();
        Assert.Equal("Vestido", _session.ActiveContent.ProductName);
    }

    [Fact]
    public void Arraste_inteiro_e_uma_etapa_mesmo_demorado()
    {
        var original = _session.Document.Elements[0].Bounds;
        _session.Select(_session.Document.Elements[0].Id);
        _session.BeginGesture();
        for (var step = 0; step < 5; step++)
        {
            _session.MoveSelection(0.5, 0.5);
            _clock.Advance(TimeSpan.FromSeconds(3));
        }

        _session.EndGesture();
        Assert.NotEqual(original, _session.Document.Elements[0].Bounds);
        _session.Undo();
        Assert.Equal(original, _session.Document.Elements[0].Bounds);
        Assert.False(_session.CanUndo);
    }

    [Fact]
    public void Cancelar_o_arraste_volta_ao_inicio_sem_deixar_etapa()
    {
        var original = _session.Document.Elements[0].Bounds;
        _session.Select(_session.Document.Elements[0].Id);
        _session.BeginGesture();
        _session.MoveSelection(1, 1);
        _session.CancelGesture();
        Assert.Equal(original, _session.Document.Elements[0].Bounds);
        Assert.False(_session.CanUndo);
        Assert.False(_session.CanRedo);
    }

    [Fact]
    public void Clique_sem_mover_nao_cria_etapa()
    {
        _session.BeginGesture();
        _session.EndGesture();
        Assert.False(_session.CanUndo);
    }

    [Fact]
    public void Nova_alteracao_descarta_o_que_podia_ser_refeito()
    {
        Type("Vestido");
        _session.Undo();
        _session.SetFieldActive(ElementKind.Price, isActive: false);
        Assert.False(_session.CanRedo);
    }

    [Fact]
    public void Alteracoes_do_desenho_contam_como_nao_salvas_e_dados_de_produto_nao()
    {
        Assert.False(_session.HasUnsavedChanges);
        Type("Vestido");
        Assert.False(_session.HasUnsavedChanges);
        _session.SetFieldActive(ElementKind.Price, isActive: false);
        Assert.True(_session.HasUnsavedChanges);
        _session.Undo();
        Assert.False(_session.HasUnsavedChanges);
    }

    [Fact]
    public void Salvar_vincula_ao_modelo_e_desfazer_nao_perde_o_nome()
    {
        _session.SetFieldActive(ElementKind.Price, isActive: false);
        _session.MarkSaved(7, "Vitrine");
        Assert.Equal(7, _session.TemplateId);
        Assert.False(_session.HasUnsavedChanges);
        _session.Undo();
        Assert.Equal("Vitrine", _session.Document.Name);
        Assert.True(_session.HasUnsavedChanges);
    }

    [Fact]
    public void Modelo_recebe_desenho_e_ajustes_de_impressao()
    {
        _session.SetPreferences(new PrintPreferences(SpeedIps: 2, Darkness: 18));
        _session.SetStoreName("Loja Sol");
        var template = new LabelTemplate();
        _session.CopyTo(template);
        Assert.Equal(2, template.PreferredSpeedIps);
        Assert.Equal(18, template.PreferredDarkness);
        Assert.Equal("Loja Sol", template.DefaultStoreName);
        Assert.Equal(3, template.Elements.Count);
    }

    [Fact]
    public void Carregar_outro_documento_descarta_o_historico()
    {
        Type("Vestido");
        _session.Load(new LabelDocument { Name = "Outro" }, templateId: 3);
        Assert.False(_session.CanUndo);
        Assert.Equal("Outro", _session.Document.Name);
        Assert.Equal(3, _session.TemplateId);
    }
}
