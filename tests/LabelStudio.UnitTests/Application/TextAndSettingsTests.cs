using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.UnitTests.Support;

namespace LabelStudio.UnitTests.Application;

public sealed class TextAndSettingsTests
{
    [Theory]
    [InlineData("59,90", 59.90)]
    [InlineData("59.90", 59.90)]
    [InlineData("59.9", 59.9)]
    [InlineData("1.234,50", 1234.5)]
    [InlineData("1234,5", 1234.5)]
    [InlineData("R$ 10", 10)]
    [InlineData("r$1.234", 1234)]
    [InlineData("0,005", 0.01)]
    public void Interpreta_precos_digitados_de_varias_formas(string text, double expected)
    {
        Assert.True(ElementTextResolver.TryParsePrice(text, out var price));
        Assert.Equal((decimal)expected, price);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("R$")]
    public void Preco_vazio_e_aceito_como_nao_informado(string text)
    {
        Assert.True(ElementTextResolver.TryParsePrice(text, out var price));
        Assert.Null(price);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("10,5,3")]
    [InlineData("1e5")]
    public void Preco_invalido_e_recusado(string text) => Assert.False(ElementTextResolver.TryParsePrice(text, out _));

    [Fact]
    public void Preco_sai_no_padrao_brasileiro() => Assert.Equal("1.234,50", ElementTextResolver.FormatPrice(1234.5m));

    [Fact]
    public void Documento_gravado_em_JSON_volta_identico()
    {
        var original = Documents.Simple(
            new CompositionSettings { Count = 2, ContentMode = ContentMode.Individual, SideMarginMm = 1 },
            Documents.Shirt,
            Documents.Pants) with { Orientation = LabelOrientation.Rotated180 };
        original.Elements[0].Prefix = "Produto: ";
        original.Elements[2].BarcodeModuleMm = 0.25;

        var json = LabelDocumentSerializer.Serialize(original);
        var copy = LabelDocumentSerializer.TryDeserialize(json)!;

        Assert.Equal(json, LabelDocumentSerializer.Serialize(copy));
        Assert.Equal(original.Contents, copy.Contents);
        Assert.Equal(original.Elements.Select(element => element.Bounds), copy.Elements.Select(element => element.Bounds));
        Assert.Contains("básica", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{\"Elements\":null}")]
    [InlineData("{\"Orientation\":\"Torta\"}")]
    public void JSON_invalido_e_ignorado_sem_excecao(string? json) => Assert.Null(LabelDocumentSerializer.TryDeserialize(json));

    [Fact]
    public void Preferencias_sao_gravadas_e_lidas_sem_perda()
    {
        var settings = new AppSettings
        {
            Theme = AppTheme.Dark,
            Unit = LengthUnit.Centimeter,
            DefaultLabelSize = new SizeMm(33.5, 22),
            DefaultMarginMm = 0.75,
            DefaultStoreName = "Loja; Exemplo x 2",
            ReviewBeforePrinting = false,
            ShowGrid = true,
            CustomSizes = [new CustomLabelSize(new SizeMm(45.5, 20), 2), new CustomLabelSize(new SizeMm(80, 60), 1)],
        };
        var restored = AppSettingsMapper.FromValues(AppSettingsMapper.ToValues(settings));
        Assert.Equal(settings.CustomSizes, restored.CustomSizes);
        Assert.Equal(settings with { CustomSizes = restored.CustomSizes }, restored);
    }

    [Fact]
    public void Preferencias_ausentes_ou_corrompidas_voltam_ao_padrao()
    {
        var restored = AppSettingsMapper.FromValues(new Dictionary<string, string>
        {
            ["Appearance.Theme"] = "Roxo",
            ["Defaults.LabelWidthMm"] = "NaN",
            ["Defaults.MarginMm"] = "-5",
            ["Printing.ReviewBeforePrinting"] = "talvez",
            ["Editor.CustomSizes"] = "lixo;10x;50x30x9;40x20x2",
        });
        var defaults = new AppSettings();
        Assert.Equal(defaults.Theme, restored.Theme);
        Assert.Equal(defaults.DefaultLabelSize, restored.DefaultLabelSize);
        Assert.Equal(defaults.DefaultMarginMm, restored.DefaultMarginMm);
        Assert.Equal(defaults.ReviewBeforePrinting, restored.ReviewBeforePrinting);
        Assert.Equal(new CustomLabelSize(new SizeMm(40, 20), 2), Assert.Single(restored.CustomSizes));
    }

    [Fact]
    public void Nome_da_copia_respeita_o_tamanho_maximo()
    {
        Assert.Equal("Camiseta (cópia)", CopyName.Create("Camiseta", 40));
        Assert.Equal(40, CopyName.Create(new string('a', 60), 40).Length);
        Assert.Equal("Modelo 3", CopyName.WithNumber("Modelo", 3, 40));
    }
}
