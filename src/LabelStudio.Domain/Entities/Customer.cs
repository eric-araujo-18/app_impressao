using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;

namespace LabelStudio.Domain.Entities;

/// <summary>Cliente da loja. Só o nome é obrigatório: os demais dados pessoais existem apenas quando a loja precisa deles.</summary>
public sealed class Customer
{
    public const int NameMaxLength = 120;
    public const int EmailMaxLength = 120;
    public const int PhoneMaxLength = 20;
    public const int AddressMaxLength = 120;
    public const int ShortTextMaxLength = 60;
    public const int NotesMaxLength = 1000;

    /// <summary>Nome que fica nas vendas de quem pediu para ter os dados apagados.</summary>
    public const string AnonymousName = "Cliente removido";

    public int Id { get; set; }

    public Guid PublicId { get; set; } = Guid.NewGuid();

    public CustomerKind Kind { get; set; } = CustomerKind.Individual;

    /// <summary>Nome, ou razão social de pessoa jurídica.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>CPF ou CNPJ sem pontuação.</summary>
    public string Document { get; set; } = string.Empty;

    public string Phone { get; set; } = string.Empty;

    public string WhatsApp { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public DateOnly? BirthDate { get; set; }

    public string PostalCode { get; set; } = string.Empty;

    public string State { get; set; } = string.Empty;

    public string City { get; set; } = string.Empty;

    public string District { get; set; } = string.Empty;

    public string Street { get; set; } = string.Empty;

    public string StreetNumber { get; set; } = string.Empty;

    public string Complement { get; set; } = string.Empty;

    public string Notes { get; set; } = string.Empty;

    /// <summary>Verdadeiro depois que os dados pessoais foram apagados a pedido do cliente; as vendas permanecem.</summary>
    public bool IsAnonymized { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    /// <summary>Endereço em uma linha, com o que tiver sido informado.</summary>
    public string Address
    {
        get
        {
            var street = string.Join(", ", new[] { Street, StreetNumber, Complement }.Where(part => part.Length > 0));
            var city = string.Join(" - ", new[] { City, State }.Where(part => part.Length > 0));
            return string.Join(" · ", new[] { street, District, city, BrazilianFormat.PostalCode(PostalCode) }.Where(part => part.Length > 0));
        }
    }

    public void Normalize()
    {
        Name = TextCleaner.Line(Name);
        Document = TaxDocument.Clean(Document);
        Phone = TextCleaner.Digits(Phone);
        WhatsApp = TextCleaner.Digits(WhatsApp);
        Email = TextCleaner.Line(Email);
        PostalCode = TextCleaner.Digits(PostalCode);
        State = TextCleaner.Line(State).ToUpperInvariant();
        City = TextCleaner.Line(City);
        District = TextCleaner.Line(District);
        Street = TextCleaner.Line(Street);
        StreetNumber = TextCleaner.Line(StreetNumber);
        Complement = TextCleaner.Line(Complement);
        Notes = TextCleaner.Paragraph(Notes);
    }

    /// <summary>Apaga tudo o que identifica a pessoa. Não pode ser desfeito.</summary>
    public void Anonymize()
    {
        Name = AnonymousName;
        Document = Phone = WhatsApp = Email = PostalCode = State = City = District = Street = StreetNumber = Complement = Notes = string.Empty;
        BirthDate = null;
        IsAnonymized = true;
    }

    public Customer Clone() => (Customer)MemberwiseClone();

    public override string ToString() => Name;
}
