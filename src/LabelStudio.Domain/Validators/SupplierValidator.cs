using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Validators;

/// <summary>Regras do cadastro de fornecedores. Só o nome é obrigatório; o que for informado precisa estar certo.</summary>
public static class SupplierValidator
{
    /// <param name="supplier">Fornecedor já normalizado.</param>
    public static IReadOnlyList<ValidationIssue> Validate(Supplier supplier)
    {
        ArgumentNullException.ThrowIfNull(supplier);
        var issues = new List<ValidationIssue>();
        FieldRules.Required(issues, "supplier.name.required", supplier.Name, "Informe o nome do fornecedor.");
        FieldRules.MaxLength(issues, "supplier.name.length", "O nome", supplier.Name, Supplier.NameMaxLength);
        FieldRules.MaxLength(issues, "supplier.company.length", "A razão social", supplier.CompanyName, Supplier.CompanyNameMaxLength);
        FieldRules.MaxLength(issues, "supplier.contact.length", "O nome do contato", supplier.ContactName, Supplier.ContactMaxLength);
        FieldRules.MaxLength(issues, "supplier.email.length", "O e-mail", supplier.Email, Supplier.EmailMaxLength);
        FieldRules.MaxLength(issues, "supplier.address.length", "O endereço", supplier.Address, Supplier.AddressMaxLength);
        FieldRules.MaxLength(issues, "supplier.city.length", "A cidade", supplier.City, Supplier.ShortTextMaxLength);
        FieldRules.MaxLength(issues, "supplier.terms.length", "A condição de pagamento", supplier.PaymentTerms, Supplier.TermsMaxLength);
        FieldRules.MaxLength(issues, "supplier.notes.length", "As observações", supplier.Notes, Supplier.NotesMaxLength);
        FieldRules.Phone(issues, "supplier.phone.length", "O telefone", supplier.Phone);
        FieldRules.Phone(issues, "supplier.whatsapp.length", "O WhatsApp", supplier.WhatsApp);
        FieldRules.Email(issues, "supplier.email.format", supplier.Email);
        CheckDocument(issues, supplier.Document);
        if (supplier.State.Length > 0 && !CustomerValidator.States.Contains(supplier.State))
        {
            issues.Add(ValidationIssue.Error("supplier.state.unknown", "Informe o estado pela sigla, como SP."));
        }

        if (supplier.LeadTimeDays is < 0 or > Supplier.MaxLeadTimeDays)
        {
            issues.Add(ValidationIssue.Error("supplier.lead.range", $"O prazo de entrega vai de 0 a {Supplier.MaxLeadTimeDays} dias."));
        }

        return issues;
    }

    /// <summary>Aceita CNPJ, com ou sem letras, e CPF, para quem compra de pessoa física.</summary>
    private static void CheckDocument(List<ValidationIssue> issues, string document)
    {
        switch (document.Length)
        {
            case 0:
                return;
            case TaxDocument.CpfLength when !TaxDocument.IsCpf(document):
                issues.Add(ValidationIssue.Error("supplier.document.cpf", "Este CPF não é válido. Confira os números."));
                return;
            case TaxDocument.CnpjLength when !TaxDocument.IsCnpj(document):
                issues.Add(ValidationIssue.Error("supplier.document.cnpj", "Este CNPJ não é válido. Confira os caracteres."));
                return;
            case TaxDocument.CpfLength or TaxDocument.CnpjLength:
                return;
            default:
                issues.Add(ValidationIssue.Error("supplier.document.length", "O CNPJ tem 14 caracteres e o CPF, 11 números."));
                return;
        }
    }
}
