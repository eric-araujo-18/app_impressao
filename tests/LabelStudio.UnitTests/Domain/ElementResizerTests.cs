using LabelStudio.Domain.Presets;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.UnitTests.Domain;

public sealed class ElementResizerTests
{
    private static readonly SizeMm Label = new(50, 30);
    private static readonly RectMm Box = new(10, 10, 20, 5);

    [Theory]
    [InlineData(ResizeHandle.Right, 5, 0, 10, 10, 25, 5)]
    [InlineData(ResizeHandle.Left, 5, 0, 15, 10, 15, 5)]
    [InlineData(ResizeHandle.Top, 0, -4, 10, 6, 20, 9)]
    [InlineData(ResizeHandle.BottomRight, 5, 5, 10, 10, 25, 10)]
    [InlineData(ResizeHandle.Right, 999, 0, 10, 10, 40, 5)]
    [InlineData(ResizeHandle.Left, 999, 0, 29, 10, 1, 5)]
    [InlineData(ResizeHandle.TopLeft, -999, -999, 0, 0, 30, 15)]
    public void Alcas_movem_apenas_as_bordas_delas(
        ResizeHandle handle, double deltaX, double deltaY, double x, double y, double width, double height)
    {
        var result = ElementResizer.ResizeFreely(Box, handle, deltaX, deltaY, Label, 1);
        Assert.Equal(new RectMm(x, y, width, height), result.Bounds);
        Assert.Equal(1, result.Scale);
    }

    [Theory]
    [InlineData(ResizeHandle.BottomRight, 20, 5, 2)]
    [InlineData(ResizeHandle.TopLeft, -10, -2.5, 1.5)]
    [InlineData(ResizeHandle.BottomRight, 999, 999, 2)]
    [InlineData(ResizeHandle.BottomRight, -999, -999, 0.2)]
    public void Cantos_proporcionais_mantem_a_proporcao_e_o_canto_oposto(ResizeHandle handle, double deltaX, double deltaY, double scale)
    {
        var result = ElementResizer.ResizeProportionally(Box, handle, deltaX, deltaY, Label, 1);
        Assert.Equal(scale, result.Scale, 6);
        Assert.Equal(Box.Width / Box.Height, result.Bounds.Width / result.Bounds.Height, 6);
        Assert.True(RectMm.FromSize(Label).Contains(result.Bounds));
        if (handle == ResizeHandle.TopLeft)
        {
            Assert.Equal(Box.Right, result.Bounds.Right, 6);
            Assert.Equal(Box.Bottom, result.Bounds.Bottom, 6);
        }
        else
        {
            Assert.Equal(Box.X, result.Bounds.X, 6);
            Assert.Equal(Box.Y, result.Bounds.Y, 6);
        }
    }

    [Fact]
    public void Etiqueta_inicial_e_valida_em_todos_os_tamanhos_oferecidos()
    {
        foreach (var preset in LabelSizePresets.All)
        {
            var document = StarterLabel.Create(preset.Size, 1.5, 2, "Loja", "Arial");
            Assert.Empty(LabelDocumentValidator.Validate(document));
        }
    }
}
