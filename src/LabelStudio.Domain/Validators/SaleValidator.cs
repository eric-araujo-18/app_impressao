using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Validators;

/// <summary>Regras de uma venda prestes a ser gravada. Saldo e situação dos produtos são conferidos dentro da transação.</summary>
public static class SaleValidator
{
    public const decimal MaxTotal = 99_999_999.99m;

    private const int MinCardLength = 13;
    private const int MaxCardLength = 19;

    public static IReadOnlyList<ValidationIssue> Validate(Sale sale)
    {
        ArgumentNullException.ThrowIfNull(sale);
        var issues = new List<ValidationIssue>();
        if (sale.Items.Count == 0)
        {
            issues.Add(ValidationIssue.Error("sale.items.required", "Inclua pelo menos um produto na venda."));
            return issues;
        }

        foreach (var item in sale.Items)
        {
            FieldRules.Quantity(issues, "sale.quantity", $"A quantidade de \"{item.Description}\"", item.Quantity, item.Unit);
            if (item.Quantity == 0)
            {
                issues.Add(ValidationIssue.Error("sale.quantity.zero", $"Informe a quantidade de \"{item.Description}\"."));
            }
        }

        if (sale.Total > MaxTotal)
        {
            issues.Add(ValidationIssue.Error("sale.total.limit", $"O total pode ser no máximo {BrazilianFormat.Money(MaxTotal)}."));
        }

        FieldRules.MaxLength(issues, "sale.notes.length", "As observações", sale.Notes, Sale.NotesMaxLength);
        foreach (var payment in sale.Payments)
        {
            ValidatePayment(issues, payment);
        }

        if (ContainsCardNumber(sale.Notes) || sale.Payments.Any(HasCardNumber))
        {
            issues.Add(ValidationIssue.Error(
                "payment.card.forbidden", "Parece haver um número de cartão nas observações. Por segurança ele não pode ser guardado: apague-o."));
        }

        var paid = sale.Payments.Sum(payment => payment.Amount);
        if (paid != sale.Total && issues.All(issue => issue.Code != "payment.amount.required"))
        {
            var difference = BrazilianFormat.Money(Math.Abs(sale.Total - paid));
            issues.Add(ValidationIssue.Error(
                "payment.total.mismatch",
                paid < sale.Total
                    ? $"Faltam {difference} para as formas de pagamento somarem o total da venda."
                    : $"As formas de pagamento passam do total da venda em {difference}."));
        }

        return issues;
    }

    /// <summary>
    /// Reconhece uma sequência com o tamanho e o dígito verificador de um cartão, mesmo separada por espaços, pontos ou traços. Um número
    /// completo de cartão nunca pode ser guardado.
    /// </summary>
    public static bool ContainsCardNumber(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var digits = new List<int>();
        foreach (var character in text + "\n")
        {
            if (char.IsAsciiDigit(character))
            {
                digits.Add(character - '0');
            }
            else if (character is not (' ' or '-' or '.'))
            {
                if (digits.Count is >= MinCardLength and <= MaxCardLength && HasLuhnDigit(digits))
                {
                    return true;
                }

                digits.Clear();
            }
        }

        return false;
    }

    /// <summary>O identificador do PIX e do boleto também é uma sequência longa de números, por isso só conta nos cartões.</summary>
    private static bool HasCardNumber(SalePayment payment) =>
        ContainsCardNumber(payment.Notes) || (payment.Method.IsCard() && ContainsCardNumber(payment.Reference));

    private static void ValidatePayment(List<ValidationIssue> issues, SalePayment payment)
    {
        var name = payment.Method.ToDisplayName();
        if (payment.Amount <= 0)
        {
            issues.Add(ValidationIssue.Error("payment.amount.required", $"Informe o valor em {name}."));
        }

        if (payment.ReceivedAmount < 0 || payment.ReceivedAmount > Math.Max(0, payment.Amount))
        {
            issues.Add(ValidationIssue.Error("payment.received.range", $"O valor recebido em {name} não pode passar do valor combinado."));
        }

        if (payment.Installments is < 1 or > SalePayment.MaxInstallments)
        {
            issues.Add(ValidationIssue.Error("payment.installments.range", $"As parcelas vão de 1 a {SalePayment.MaxInstallments}."));
        }

        FieldRules.MaxLength(issues, "payment.reference.length", "O identificador", payment.Reference, SalePayment.ReferenceMaxLength);
        FieldRules.MaxLength(issues, "payment.notes.length", "A observação do pagamento", payment.Notes, SalePayment.NotesMaxLength);
    }

    private static bool HasLuhnDigit(List<int> digits)
    {
        var sum = 0;
        for (var index = 0; index < digits.Count; index++)
        {
            var digit = digits[^(index + 1)];
            if (index % 2 == 1)
            {
                digit *= 2;
                digit = digit > 9 ? digit - 9 : digit;
            }

            sum += digit;
        }

        return sum % 10 == 0;
    }
}
