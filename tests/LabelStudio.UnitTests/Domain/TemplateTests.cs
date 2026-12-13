using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Presets;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Printers.Elgin;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Domain;

public sealed class TemplateTests
{
    public static TheoryData<string> ExampleNames => [.. DefaultTemplates.Create().Select(template => template.Name)];

    [Fact]
    public void Ha_um_exemplo_para_cada_uso_pedido() => Assert.Equal(5, DefaultTemplates.Create().Count);

    [Theory]
    [MemberData(nameof(ExampleNames))]
    public void Exemplos_sao_validos_e_cabem_na_impressora_de_referencia(string name)
    {
        var template = DefaultTemplates.Create().Single(item => item.Name == name);
        Assert.Empty(LabelTemplateValidator.Validate(template));
        Assert.Empty(PrintCompatibilityValidator.Validate(template.ToDocument(), new ElginL42ProFull().Profile, new PrinterConfiguration()));
    }

    [Fact]
    public void Documento_do_modelo_e_uma_copia_independente()
    {
        var template = DefaultTemplates.Create()[0];
        var document = template.ToDocument();
        document.Elements[0].XMm += 5;
        Assert.NotEqual(document.Elements[0].XMm, template.Elements[0].XMm);
    }

    [Fact]
    public void Salvar_e_reabrir_preserva_toda_a_aparencia()
    {
        var original = Documents.Simple(new CompositionSettings
        {
            Count = 3,
            SpacingMm = 2.5,
            SideMarginMm = 1,
            Arrangement = LabelArrangement.Stacked,
            StackedFeed = StackedFeed.SingleForm,
            ContentMode = ContentMode.Individual,
        }) with
        {
            Orientation = LabelOrientation.Rotated270,
            Margins = new Margins(1, 2, 3, 4),
            Contents = [Documents.Shirt with { StoreName = "Loja Exemplo" }],
        };
        var template = new LabelTemplate { Name = original.Name };
        template.ApplyDocument(original);
        var reopened = template.ToDocument();

        Assert.Equal(original.LabelSize, reopened.LabelSize);
        Assert.Equal(original.Margins, reopened.Margins);
        Assert.Equal(original.Orientation, reopened.Orientation);
        Assert.Equal(original.Composition, reopened.Composition);
        Assert.Equal(original.Elements.Select(element => element.Bounds), reopened.Elements.Select(element => element.Bounds));
        Assert.Equal("Loja Exemplo", Assert.Single(reopened.Contents).StoreName);
        Assert.True(reopened.Contents[0].IsProductEmpty);
    }

    [Fact]
    public void Duplicar_gera_elementos_com_novos_identificadores()
    {
        var template = DefaultTemplates.Create()[0];
        template.Id = 7;
        var copy = template.Duplicate("Outro nome");
        Assert.Equal(0, copy.Id);
        Assert.Equal(template.Elements.Count, copy.Elements.Count);
        Assert.Empty(copy.Elements.Select(element => element.Id).Intersect(template.Elements.Select(element => element.Id)));
    }

    [Fact]
    public void Tamanhos_predefinidos_respeitam_os_limites_da_impressora()
    {
        var profile = new ElginL42ProFull().Profile;
        Assert.All(LabelSizePresets.All, preset =>
        {
            var composition = new CompositionSettings { Count = preset.Columns, SpacingMm = LabelSizePresets.ColumnSpacingMm };
            var document = Documents.Simple(composition) with { LabelSize = preset.Size };
            Assert.DoesNotContain(
                PrintCompatibilityValidator.Validate(document, profile, new PrinterConfiguration()),
                issue => issue.Severity == IssueSeverity.Error);
        });
    }
}
