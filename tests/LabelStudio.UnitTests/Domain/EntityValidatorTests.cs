using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;
using LabelStudio.Infrastructure.Printers.Elgin;

namespace LabelStudio.UnitTests.Domain;

/// <summary>Produtos, modelos e impressoras.</summary>
public sealed class EntityValidatorTests
{
    private static readonly ElginL42ProFull Elgin = new();

    /// <summary>O LabelStudio grava um produto simples, que no cadastro comum é um produto com uma única variação.</summary>
    private static IReadOnlyList<ValidationIssue> Validate(Product product)
    {
        var family = ProductFamily.FromLabelData(product);
        family.Normalize();
        family.ApplyToVariations();
        return ProductFamilyValidator.Validate(family);
    }

    [Fact]
    public void Produto_precisa_apenas_do_nome()
    {
        Assert.Empty(Validate(new Product { Name = "Camiseta" }));
        Assert.Equal("product.name.required", Assert.Single(Validate(new Product { Name = "  " })).Code);
    }

    [Fact]
    public void Produto_com_preco_negativo_ou_texto_longo_e_recusado()
    {
        var product = new Product { Name = "Camiseta", Price = -1, Code = new string('9', Product.CodeMaxLength + 1) };
        var codes = Validate(product).Select(issue => issue.Code).ToList();
        Assert.Contains("product.price.negative", codes);
        Assert.Contains("product.code.length", codes);
    }

    [Fact]
    public void Normalizar_remove_espacos_e_quebras_coladas_de_planilhas()
    {
        var product = new Product { Name = "  Camiseta\tbásica\r\n", Barcode = " 789 " };
        product.Normalize();
        Assert.Equal("Camiseta básica", product.Name);
        Assert.Equal("789", product.Barcode);
    }

    [Theory]
    [InlineData(PrinterConnectionKind.WindowsQueue, "printer.queue.required")]
    [InlineData(PrinterConnectionKind.Tcp, "printer.host.required")]
    [InlineData(PrinterConnectionKind.Serial, "printer.serial.required")]
    public void Impressora_precisa_dos_dados_da_conexao(PrinterConnectionKind connection, string expectedCode)
    {
        var printer = new PrinterConfiguration { Name = "Caixa", ConnectionKind = connection };
        Assert.Contains(PrinterConfigurationValidator.Validate(printer, Elgin.Profile), issue => issue.Code == expectedCode);
    }

    [Theory]
    [InlineData("192.168.0.50", true)]
    [InlineData("impressora-caixa", true)]
    [InlineData("http://192.168.0.50", false)]
    [InlineData("impressora do caixa", false)]
    public void Valida_o_endereco_de_rede(string host, bool isValid)
    {
        var printer = new PrinterConfiguration { Name = "Caixa", ConnectionKind = PrinterConnectionKind.Tcp, Host = host };
        Assert.Equal(isValid, !PrinterConfigurationValidator.Validate(printer, Elgin.Profile).HasErrors());
    }

    [Fact]
    public void Driver_do_Windows_exige_uma_fila_do_Windows()
    {
        var printer = new PrinterConfiguration
        {
            Name = "Caixa",
            ConnectionKind = PrinterConnectionKind.Tcp,
            Host = "192.168.0.50",
            Language = PrinterLanguage.WindowsDriver,
        };
        Assert.Contains(PrinterConfigurationValidator.Validate(printer, Elgin.Profile), issue => issue.Code == "printer.driver.connection");
    }

    [Fact]
    public void Simulador_nao_exige_conexao()
    {
        var printer = new PrinterConfiguration { Name = "Simulador", ConnectionKind = PrinterConnectionKind.Simulation };
        Assert.Empty(PrinterConfigurationValidator.Validate(printer, Elgin.Profile));
    }

    [Theory]
    [InlineData("", "template.name.required")]
    [InlineData("   ", "template.name.required")]
    public void Modelo_precisa_de_nome(string name, string expectedCode) =>
        Assert.Equal(expectedCode, Assert.Single(LabelTemplateValidator.ValidateName(name)).Code);
}
