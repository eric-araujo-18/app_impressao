using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Validators;

/// <summary>
/// Regras de uma conta a pagar. Só o valor e o vencimento são obrigatórios: o fornecedor, a descrição e o número do documento ficam a
/// critério da loja.
/// </summary>
public static class PayableValidator
{
    /// <summary>Vencimentos aceitos, para pegar datas digitadas com o ano errado.</summary>
    public const int FirstYear = 2000;

    public const int LastYear = 2100;

    /// <param name="payable">Conta já normalizada.</param>
    public static IReadOnlyList<ValidationIssue> Validate(Payable payable)
    {
        ArgumentNullException.ThrowIfNull(payable);
        var issues = new List<ValidationIssue>();
        if (payable.Amount <= 0)
        {
            issues.Add(ValidationIssue.Error("payable.amount.required", "Informe o valor da conta."));
        }
        else if (payable.Amount > Payable.MaxAmount)
        {
            issues.Add(ValidationIssue.Error("payable.amount.limit", $"O valor pode ser no máximo {BrazilianFormat.Money(Payable.MaxAmount)}."));
        }
        else if (Money.Round(payable.Amount) != payable.Amount)
        {
            issues.Add(ValidationIssue.Error("payable.amount.cents", "O valor tem no máximo dois algarismos de centavos."));
        }

        if (payable.Amount < payable.Paid)
        {
            issues.Add(ValidationIssue.Error(
                "payable.amount.paid", $"Já foram pagos {BrazilianFormat.Money(payable.Paid)} desta conta: o valor não pode ser menor que isso."));
        }

        if (payable.DueOn.Year is < FirstYear or > LastYear)
        {
            issues.Add(ValidationIssue.Error("payable.due.range", "Confira a data de vencimento."));
        }

        if (!Enum.IsDefined(payable.Category))
        {
            issues.Add(ValidationIssue.Error("payable.category", "Escolha a categoria da conta."));
        }

        if (payable.InstallmentCount is < 1 or > Payable.MaxInstallments || payable.InstallmentNumber < 1 || payable.InstallmentNumber > payable.InstallmentCount)
        {
            issues.Add(ValidationIssue.Error("payable.installments", $"Uma conta pode ter de 1 a {Payable.MaxInstallments} parcelas."));
        }

        FieldRules.MaxLength(issues, "payable.description.length", "A descrição", payable.Description, Payable.DescriptionMaxLength);
        FieldRules.MaxLength(issues, "payable.document.length", "O número do documento", payable.Document, Payable.DocumentMaxLength);
        FieldRules.MaxLength(issues, "payable.notes.length", "As observações", payable.Notes, Payable.NotesMaxLength);
        return issues;
    }
}
