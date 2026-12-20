using LabelStudio.Domain.Services;

namespace LabelStudio.Domain.Entities;

/// <summary>
/// Fornecedor da loja. Só o nome é obrigatório: o resto é preenchido quando a loja precisa, como o prazo de entrega, que ajuda a saber a
/// hora de pedir de novo. Quem já tem compras ou contas não é apagado, só desativado.
/// </summary>
public sealed class Supplier
{
    public const int NameMaxLength = ProductFamily.SupplierMaxLength;
    public const int CompanyNameMaxLength = 120;
    public const int ContactMaxLength = 60;
    public const int EmailMaxLength = 120;
    public const int PhoneMaxLength = 20;
    public const int AddressMaxLength = 200;
    public const int ShortTextMaxLength = 60;
    public const int TermsMaxLength = 60;
    public const int NotesMaxLength = 1000;
    public const int MaxLeadTimeDays = 365;

    public int Id { get; set; }

    public Guid PublicId { get; set; } = Guid.NewGuid();

    /// <summary>Nome pelo qual a loja conhece o fornecedor; é o que aparece no cadastro dos produtos.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Razão social, como sai na nota fiscal.</summary>
    public string CompanyName { get; set; } = string.Empty;

    /// <summary>CNPJ ou CPF, sem pontuação.</summary>
    public string Document { get; set; } = string.Empty;

    /// <summary>Vendedor ou representante com quem a loja fala.</summary>
    public string ContactName { get; set; } = string.Empty;

    public string Phone { get; set; } = string.Empty;

    public string WhatsApp { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    /// <summary>Endereço em uma linha: rua, número e bairro.</summary>
    public string Address { get; set; } = string.Empty;

    public string City { get; set; } = string.Empty;

    public string State { get; set; } = string.Empty;

    /// <summary>Condição de pagamento combinada, como "30/60/90 dias".</summary>
    public string PaymentTerms { get; set; } = string.Empty;

    /// <summary>Dias entre o pedido e a chegada da mercadoria; usado na sugestão de compra.</summary>
    public int? LeadTimeDays { get; set; }

    public string Notes { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    /// <summary>Cidade e estado, como "Fortaleza - CE".</summary>
    public string Place => string.Join(" - ", new[] { City, State }.Where(part => part.Length > 0));

    public void Normalize()
    {
        Name = TextCleaner.Line(Name);
        CompanyName = TextCleaner.Line(CompanyName);
        Document = TaxDocument.Clean(Document);
        ContactName = TextCleaner.Line(ContactName);
        Phone = TextCleaner.Digits(Phone);
        WhatsApp = TextCleaner.Digits(WhatsApp);
        Email = TextCleaner.Line(Email);
        Address = TextCleaner.Line(Address);
        City = TextCleaner.Line(City);
        State = TextCleaner.Line(State).ToUpperInvariant();
        PaymentTerms = TextCleaner.Line(PaymentTerms);
        Notes = TextCleaner.Paragraph(Notes);
    }

    public Supplier Clone() => (Supplier)MemberwiseClone();

    public override string ToString() => Name;
}
