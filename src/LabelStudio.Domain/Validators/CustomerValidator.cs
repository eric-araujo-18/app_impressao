using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Validators;

/// <summary>Regras do cadastro de clientes. Só o nome é obrigatório; o que for informado precisa estar certo.</summary>
public static class CustomerValidator
{
    private const int MinPhoneDigits = 10;
    private const int MaxPhoneDigits = 13;

    public static IReadOnlyList<string> States { get; } =
    [
        "AC", "AL", "AM", "AP", "BA", "CE", "DF", "ES", "GO", "MA", "MG", "MS", "MT", "PA",
        "PB", "PE", "PI", "PR", "RJ", "RN", "RO", "RR", "RS", "SC", "SE", "SP", "TO",
    ];

    /// <param name="customer">Cliente já normalizado.</param>
    /// <param name="today">Data local, para conferir o nascimento.</param>
    public static IReadOnlyList<ValidationIssue> Validate(Customer customer, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(customer);
        var issues = new List<ValidationIssue>();
        FieldRules.Required(
            issues,
            "customer.name.required",
            customer.Name,
            customer.Kind == CustomerKind.Company ? "Informe a razão social." : "Informe o nome do cliente.");
        FieldRules.MaxLength(issues, "customer.name.length", "O nome", customer.Name, Customer.NameMaxLength);
        FieldRules.MaxLength(issues, "customer.email.length", "O e-mail", customer.Email, Customer.EmailMaxLength);
        FieldRules.MaxLength(issues, "customer.street.length", "A rua", customer.Street, Customer.AddressMaxLength);
        FieldRules.MaxLength(issues, "customer.number.length", "O número", customer.StreetNumber, Customer.ShortTextMaxLength);
        FieldRules.MaxLength(issues, "customer.complement.length", "O complemento", customer.Complement, Customer.ShortTextMaxLength);
        FieldRules.MaxLength(issues, "customer.district.length", "O bairro", customer.District, Customer.ShortTextMaxLength);
        FieldRules.MaxLength(issues, "customer.city.length", "A cidade", customer.City, Customer.ShortTextMaxLength);
        FieldRules.MaxLength(issues, "customer.notes.length", "As observações", customer.Notes, Customer.NotesMaxLength);
        CheckDocument(issues, customer);
        CheckPhone(issues, "customer.phone.length", "O telefone", customer.Phone);
        CheckPhone(issues, "customer.whatsapp.length", "O WhatsApp", customer.WhatsApp);
        if (customer.Email.Length > 0 && !IsEmail(customer.Email))
        {
            issues.Add(ValidationIssue.Error("customer.email.format", "Confira o e-mail: o formato é nome@empresa.com.br."));
        }

        if (customer.PostalCode.Length is not (0 or 8))
        {
            issues.Add(ValidationIssue.Error("customer.postal.length", "O CEP tem 8 números."));
        }

        if (customer.State.Length > 0 && !States.Contains(customer.State))
        {
            issues.Add(ValidationIssue.Error("customer.state.unknown", "Informe o estado pela sigla, como SP."));
        }

        if (customer.BirthDate is { } birth && (birth > today || birth.Year < 1900))
        {
            issues.Add(ValidationIssue.Error("customer.birth.range", "Confira a data de nascimento."));
        }

        return issues;
    }

    private static void CheckDocument(List<ValidationIssue> issues, Customer customer)
    {
        if (customer.Document.Length == 0)
        {
            return;
        }

        if (customer.Kind == CustomerKind.Individual && !TaxDocument.IsCpf(customer.Document))
        {
            issues.Add(ValidationIssue.Error("customer.document.cpf", "Este CPF não é válido. Confira os números."));
        }
        else if (customer.Kind == CustomerKind.Company && !TaxDocument.IsCnpj(customer.Document))
        {
            issues.Add(ValidationIssue.Error("customer.document.cnpj", "Este CNPJ não é válido. Confira os caracteres."));
        }
    }

    private static void CheckPhone(List<ValidationIssue> issues, string code, string field, string digits)
    {
        if (digits.Length > 0 && digits.Length is < MinPhoneDigits or > MaxPhoneDigits)
        {
            issues.Add(ValidationIssue.Error(code, $"{field} precisa do DDD e do número, como (11) 91234-5678."));
        }
    }

    private static bool IsEmail(string email)
    {
        var at = email.IndexOf('@', StringComparison.Ordinal);
        return at > 0
            && at == email.LastIndexOf('@')
            && !email.Contains(' ', StringComparison.Ordinal)
            && email.IndexOf('.', at) > at + 1
            && email[^1] != '.';
    }
}
