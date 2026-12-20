using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace StockManager.UnitTests;

/// <summary>Cadastro de fornecedores: só o nome é obrigatório, e o que for informado precisa estar certo.</summary>
public sealed class SupplierTests
{
    private static IReadOnlyList<string> Codes(IEnumerable<ValidationIssue> issues) => [.. issues.Select(issue => issue.Code)];

    private static IReadOnlyList<string> Check(Supplier supplier)
    {
        supplier.Normalize();
        return Codes(SupplierValidator.Validate(supplier));
    }

    [Fact]
    public void Fornecedor_precisa_so_do_nome()
    {
        Assert.Empty(Check(new Supplier { Name = "Calçados Sul" }));
        Assert.Equal(["supplier.name.required"], Check(new Supplier { Name = "   " }));
        Assert.Equal(["supplier.name.length"], Check(new Supplier { Name = new string('a', Supplier.NameMaxLength + 1) }));
    }

    [Fact]
    public void Cadastro_completo_e_limpo_ao_gravar()
    {
        var supplier = new Supplier
        {
            Name = "  Calçados Sul ",
            CompanyName = "Calçados Sul Ltda",
            Document = "11.222.333/0001-81",
            Phone = "(51) 3333-4444",
            WhatsApp = "(51) 91234-5678",
            Email = " vendas@calcadossul.com.br ",
            City = "Novo Hamburgo",
            State = "rs",
            PaymentTerms = "30/60/90 dias",
            LeadTimeDays = 15,
        };

        Assert.Empty(Check(supplier));
        Assert.Equal(
            ("Calçados Sul", "11222333000181", "5133334444", "51912345678", "vendas@calcadossul.com.br", "RS", "Novo Hamburgo - RS"),
            (supplier.Name, supplier.Document, supplier.Phone, supplier.WhatsApp, supplier.Email, supplier.State, supplier.Place));
    }

    [Fact]
    public void Aceita_cpf_de_quem_vende_como_pessoa_fisica() =>
        Assert.Empty(Check(new Supplier { Name = "Costureira", Document = "529.982.247-25" }));

    [Fact]
    public void Confere_o_que_foi_informado()
    {
        Assert.Equal(["supplier.document.length"], Check(new Supplier { Name = "A", Document = "123" }));
        Assert.Equal(["supplier.document.cpf"], Check(new Supplier { Name = "A", Document = "529.982.247-24" }));
        Assert.Equal(["supplier.document.cnpj"], Check(new Supplier { Name = "A", Document = "11.222.333/0001-80" }));
        Assert.Equal(
            ["supplier.phone.length", "supplier.whatsapp.length", "supplier.email.format", "supplier.state.unknown"],
            Check(new Supplier { Name = "A", Phone = "123", WhatsApp = "12345678901234", Email = "vendas@", State = "XX" }));
        Assert.Equal(["supplier.lead.range"], Check(new Supplier { Name = "A", LeadTimeDays = Supplier.MaxLeadTimeDays + 1 }));
        Assert.Equal(["supplier.lead.range"], Check(new Supplier { Name = "A", LeadTimeDays = -1 }));
        Assert.Empty(Check(new Supplier { Name = "A", LeadTimeDays = 0 }));
    }

    [Fact]
    public void Local_junta_cidade_e_estado_que_existirem()
    {
        Assert.Equal("Franca", new Supplier { City = "Franca" }.Place);
        Assert.Equal("SP", new Supplier { State = "SP" }.Place);
        Assert.Equal(string.Empty, new Supplier().Place);
    }
}
