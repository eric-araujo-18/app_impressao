using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;

namespace StockManager.UnitTests;

/// <summary>Produtos, variações, códigos e clientes.</summary>
public sealed class RegistrationTests
{
    private static readonly DateOnly Today = new(2026, 12, 14);

    private static ProductFamily Shirt(params (string Size, string Color)[] variations) => new()
    {
        Name = "Camisa polo",
        Price = 100,
        Cost = 40,
        Variations = variations.Length == 0
            ? [new Product()]
            : [.. variations.Select(variation => new Product { Size = variation.Size, Color = variation.Color })],
    };

    private static IReadOnlyList<string> Check(ProductFamily family)
    {
        family.Normalize();
        family.ApplyToVariations();
        return [.. ProductFamilyValidator.Validate(family).Select(issue => issue.Code).Distinct()];
    }

    [Fact]
    public void Produto_simples_precisa_so_do_nome()
    {
        Assert.Empty(Check(new ProductFamily { Name = "Boné", Variations = [new Product()] }));
        Assert.Equal(["product.name.required"], Check(new ProductFamily { Variations = [new Product()] }));
        Assert.Equal(["product.variations.required"], Check(new ProductFamily { Name = "Boné" }));
    }

    [Fact]
    public void Variacoes_recebem_os_dados_do_produto_e_guardam_os_proprios()
    {
        var family = Shirt(("M", "Azul"), ("G", "Azul"));
        family.MinimumStock = 2;
        family.Variations[1].HasOwnPrice = true;
        family.Variations[1].Price = 120;
        Assert.Empty(Check(family));
        Assert.Equal([100m, 120m], family.Variations.Select(variation => variation.Price));
        Assert.Equal([40m, 40m], family.Variations.Select(variation => variation.Cost));
        Assert.All(family.Variations, variation => Assert.Equal(("Camisa polo", 2m), (variation.Name, variation.MinimumStock)));
        Assert.Equal("Camisa polo · G · Azul", new Product { Name = "Camisa polo", Size = "G", Color = "Azul" }.FullName);
    }

    [Fact]
    public void Produto_sem_grade_nao_tem_valores_proprios_na_variacao()
    {
        var family = Shirt();
        family.Variations[0].HasOwnPrice = true;
        family.Variations[0].Price = 1;
        Assert.Empty(Check(family));
        Assert.Equal((100m, false), (family.Variations[0].Price, family.Variations[0].HasOwnPrice));
    }

    [Fact]
    public void Variacao_repetida_ou_sem_nome_e_recusada()
    {
        Assert.Equal(["product.variations.repeated"], Check(Shirt(("M", "Azul"), ("m", "azul"))));
        Assert.Equal(["product.variations.unnamed"], Check(Shirt(("M", ""), ("", ""))));
    }

    [Fact]
    public void Codigo_repetido_entre_variacoes_e_recusado()
    {
        var family = Shirt(("M", ""), ("G", ""));
        family.Variations[0].Code = "CAM-1";
        family.Variations[1].Code = "cam-1";
        family.Variations[0].Barcode = family.Variations[1].Barcode = "123";
        Assert.Equal(["product.code.repeated", "product.barcode.repeated"], Check(family));
    }

    [Theory]
    [InlineData(100, "product.promotion.price")]
    [InlineData(0, "product.promotion.value")]
    [InlineData(-5, "product.promotion.value")]
    public void Preco_promocional_precisa_ser_menor_que_o_de_venda(decimal promotional, string expected)
    {
        var family = Shirt();
        family.PromotionalPrice = promotional;
        Assert.Equal([expected], Check(family));
    }

    [Fact]
    public void Promocao_vale_do_primeiro_ao_ultimo_dia()
    {
        var family = Shirt();
        family.PromotionalPrice = 79.9m;
        family.PromotionStartsOn = Today;
        family.PromotionEndsOn = Today.AddDays(1);
        Assert.Empty(Check(family));
        var prices = Enumerable.Range(-1, 4).Select(offset => family.GetPrice(family.Variations[0], Today.AddDays(offset)));
        Assert.Equal([100m, 79.9m, 79.9m, 100m], prices);

        family.PromotionEndsOn = Today.AddDays(-1);
        Assert.Equal(["product.promotion.dates"], Check(family));
    }

    [Fact]
    public void Quantidade_de_unidade_inteira_nao_aceita_fracao()
    {
        var family = Shirt();
        family.MinimumStock = 1.5m;
        Assert.Equal(["product.minimum.fraction"], Check(family));
        family.Unit = MeasureUnit.Meter;
        Assert.Empty(Check(family));
        family.MinimumStock = 1.2345m;
        Assert.Equal(["product.minimum.fraction"], Check(family));
        family.MinimumStock = 5;
        family.MaximumStock = 4;
        Assert.Equal(["product.maximum.order"], Check(family));
    }

    [Theory]
    [InlineData("7891234567895", null)]
    [InlineData("7891234567890", "product.barcode.digit")]
    [InlineData("96385074", null)]
    [InlineData("12345678", "product.barcode.digit")]
    [InlineData("1000000001", null)]
    [InlineData("CAM-001", null)]
    [InlineData("CALÇA", "product.barcode.character")]
    public void Codigo_oficial_tem_o_digito_conferido_e_o_interno_nao(string barcode, string? expected) =>
        Assert.Equal(expected, ProductFamilyValidator.ValidateBarcode(barcode)?.Code);

    [Fact]
    public void Edicao_no_LabelStudio_preserva_o_que_ele_nao_mostra()
    {
        var family = Shirt(("M", "Azul"), ("G", "Azul"));
        family.Id = 1;
        family.Code = "PRD-1";
        family.Supplier = "Malharia";
        family.ApplyToVariations();
        for (var index = 0; index < 2; index++)
        {
            family.Variations[index].Id = index + 1;
            family.Variations[index].Code = $"PRD-1-0{index + 1}";
        }

        var edited = family.Variations[0].Clone();
        edited.Family = new ProductFamily { Brand = "Sol e Mar" };
        edited.Name = "Camisa polo piquê";
        edited.Price = 90;
        edited.Code = "NOVO";
        family.ReceiveLabelData(edited);
        family.ApplyToVariations();

        Assert.Equal(("Camisa polo piquê", "Sol e Mar", "PRD-1", 100m), (family.Name, family.Brand, family.Code, family.Price));
        Assert.Equal((90m, true, 40m, "NOVO"), (family.Variations[0].Price, family.Variations[0].HasOwnPrice, family.Variations[0].Cost, family.Variations[0].Code));
        Assert.Equal((100m, false, "Camisa polo piquê"), (family.Variations[1].Price, family.Variations[1].HasOwnPrice, family.Variations[1].Name));
        Assert.Equal("Malharia", family.Supplier);
    }

    [Theory]
    [InlineData("529.982.247-25", true)]
    [InlineData("52998224725", true)]
    [InlineData("529.982.247-24", false)]
    [InlineData("111.111.111-11", false)]
    [InlineData("1234", false)]
    public void Cpf(string text, bool expected) => Assert.Equal(expected, TaxDocument.IsCpf(text));

    [Theory]
    [InlineData("11.222.333/0001-81", true)]
    [InlineData("11.222.333/0001-80", false)]
    [InlineData("00.000.000/0000-00", false)]
    [InlineData("12.ABC.345/01DE-35", true)]
    [InlineData("12.abc.345/01de-35", true)]
    [InlineData("12.ABC.345/01DE-36", false)]
    public void Cnpj_numerico_e_com_letras(string text, bool expected) => Assert.Equal(expected, TaxDocument.IsCnpj(text));

    [Fact]
    public void Documento_e_telefone_sao_guardados_sem_pontuacao_e_mostrados_com_ela()
    {
        var customer = new Customer { Name = " Ana  ", Document = "529.982.247-25", Phone = "(11) 91234-5678", PostalCode = "01310-100", State = "sp" };
        customer.Normalize();
        Assert.Equal(("Ana", "52998224725", "11912345678", "01310100", "SP"), (customer.Name, customer.Document, customer.Phone, customer.PostalCode, customer.State));
        Assert.Equal("529.982.247-25", TaxDocument.Format(customer.Document));
        Assert.Equal("(11) 91234-5678", BrazilianFormat.Phone(customer.Phone));
        Assert.Equal("01310-100", BrazilianFormat.PostalCode(customer.PostalCode));
        Assert.Empty(CustomerValidator.Validate(customer, Today));
    }

    [Fact]
    public void Cliente_informa_so_o_que_quiser_mas_o_informado_precisa_estar_certo()
    {
        Assert.Empty(CustomerValidator.Validate(new Customer { Name = "Ana" }, Today));
        var customer = new Customer
        {
            Document = "123", Phone = "123", WhatsApp = "12345678901234", Email = "ana@", PostalCode = "123", State = "XX", BirthDate = Today.AddDays(1),
        };
        Assert.Equal(
            [
                "customer.name.required", "customer.document.cpf", "customer.phone.length", "customer.whatsapp.length", "customer.email.format",
                "customer.postal.length", "customer.state.unknown", "customer.birth.range",
            ],
            CustomerValidator.Validate(customer, Today).Select(issue => issue.Code));
        customer = new Customer { Name = "Loja", Kind = CustomerKind.Company, Document = "52998224725" };
        Assert.Equal("customer.document.cnpj", Assert.Single(CustomerValidator.Validate(customer, Today)).Code);
    }

    [Fact]
    public void Remover_os_dados_de_um_cliente_nao_deixa_nada_que_o_identifique()
    {
        var customer = new Customer
        {
            Id = 3, Name = "Ana", Document = "52998224725", Phone = "1", WhatsApp = "2", Email = "a@b.c", BirthDate = Today, PostalCode = "3", State = "SP",
            City = "4", District = "5", Street = "6", StreetNumber = "7", Complement = "8", Notes = "9",
        };
        customer.Anonymize();
        Assert.Equal((Customer.AnonymousName, true, 3), (customer.Name, customer.IsAnonymized, customer.Id));
        var texts = typeof(Customer).GetProperties().Where(property => property.PropertyType == typeof(string) && property.CanWrite && property.Name != nameof(Customer.Name));
        Assert.All(texts, property => Assert.Equal(string.Empty, property.GetValue(customer)));
        Assert.Null(customer.BirthDate);
    }

    [Theory]
    [InlineData(0, 0, StockLevel.Out)]
    [InlineData(-1, 0, StockLevel.Out)]
    [InlineData(3, 3, StockLevel.Low)]
    [InlineData(4, 3, StockLevel.Normal)]
    [InlineData(1, 0, StockLevel.Normal)]
    public void Situacao_do_estoque(decimal stock, decimal minimum, StockLevel expected) =>
        Assert.Equal(expected, ProductFamily.GetStockLevel(stock, minimum));

    [Fact]
    public void Lancamento_manual_precisa_so_da_quantidade()
    {
        Assert.Empty(StockMovementValidator.Validate(StockMovementKind.Purchase, 3, MeasureUnit.Unit, "Compra", ""));
        Assert.Empty(StockMovementValidator.Validate(StockMovementKind.Loss, 1, MeasureUnit.Unit, " ", ""));
        Assert.Equal(
            ["stock.quantity.zero"],
            StockMovementValidator.Validate(StockMovementKind.Loss, 0, MeasureUnit.Unit, " ", "").Select(issue => issue.Code));
        Assert.Equal(
            ["stock.cost.negative"],
            StockMovementValidator.Validate(StockMovementKind.Purchase, 2, MeasureUnit.Unit, "", "", unitCost: -1).Select(issue => issue.Code));
        Assert.Empty(StockMovementValidator.Validate(StockMovementKind.Purchase, 2, MeasureUnit.Unit, "", "", "NF 123", 39.9m));
        Assert.Equal("stock.kind", Assert.Single(StockMovementValidator.Validate(StockMovementKind.Sale, 1, MeasureUnit.Unit, "x", "")).Code);
        Assert.Empty(StockMovementValidator.Validate(StockMovementKind.Adjustment, 0, MeasureUnit.Unit, "Contagem", ""));
    }
}
