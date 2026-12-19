using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Domain.Services;

/// <summary>O que entrou por uma forma de pagamento enquanto o caixa esteve aberto.</summary>
/// <param name="Method">Forma de pagamento.</param>
/// <param name="AtSales">Recebido no momento das vendas.</param>
/// <param name="Receipts">Recebido de parcelas e de vendas a prazo.</param>
public sealed record MethodTotal(PaymentMethod Method, decimal AtSales, decimal Receipts)
{
    public decimal Total => AtSales + Receipts;
}

/// <summary>Vendas e recebimentos registrados enquanto o caixa esteve aberto, lidos do banco.</summary>
/// <param name="Sales">Vendas do período, com os pagamentos e os recebimentos de cada um, mesmo as canceladas depois.</param>
/// <param name="Receipts">Recebimentos registrados no período e não estornados.</param>
/// <param name="Refunds">Dinheiro devolvido a clientes no período, por devoluções e cancelamentos.</param>
public sealed record CashActivity(IReadOnlyList<Sale> Sales, IReadOnlyList<PaymentReceipt> Receipts, decimal Refunds);

/// <summary>Resumo do caixa: de onde veio e para onde foi o dinheiro da gaveta, e quanto deveria haver nela.</summary>
public sealed record CashSummary(
    decimal Opening,
    decimal CashSales,
    decimal CashReceipts,
    decimal Additions,
    decimal Withdrawals,
    decimal Expenses,
    IReadOnlyList<MethodTotal> Methods,
    int SalesCount,
    decimal SalesTotal,
    decimal Deferred,
    decimal Refunds)
{
    /// <summary>Dinheiro que deveria estar na gaveta.</summary>
    public decimal Expected => Opening + CashSales + CashReceipts + Additions - Withdrawals - Expenses;

    /// <summary>Tudo o que entrou, em todas as formas de pagamento.</summary>
    public decimal Received => Methods.Sum(method => method.Total);
}

/// <summary>Regras do caixa da loja: abertura, lançamentos, fechamento e a conta do dinheiro que deveria estar na gaveta.</summary>
public static class CashRegister
{
    public const decimal MaxAmount = 9_999_999.99m;

    /// <summary>Monta o resumo de um caixa a partir das vendas e recebimentos do período em que esteve aberto.</summary>
    public static CashSummary Summarize(CashSession session, CashActivity activity)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(activity);
        var atSales = activity.Sales
            .SelectMany(sale => sale.Payments)
            .GroupBy(payment => payment.Method)
            .ToDictionary(group => group.Key, group => group.Sum(payment => payment.ReceivedAtSale));
        var receipts = activity.Receipts
            .Where(receipt => receipt.IsActive)
            .GroupBy(receipt => receipt.Method)
            .ToDictionary(group => group.Key, group => group.Sum(receipt => receipt.Amount));
        // O dinheiro, que é o que está na gaveta, vem primeiro.
        var methods = atSales.Keys.Union(receipts.Keys)
            .OrderBy(method => method == PaymentMethod.Cash ? 0 : 1)
            .ThenBy(method => method)
            .Select(method => new MethodTotal(method, atSales.GetValueOrDefault(method), receipts.GetValueOrDefault(method)))
            .Where(total => total.Total != 0)
            .ToList();
        var entries = session.Entries;
        return new CashSummary(
            session.OpeningAmount,
            atSales.GetValueOrDefault(PaymentMethod.Cash),
            receipts.GetValueOrDefault(PaymentMethod.Cash),
            entries.Where(entry => entry.Kind == CashEntryKind.Addition).Sum(entry => entry.Amount),
            entries.Where(entry => entry.Kind == CashEntryKind.Withdrawal).Sum(entry => entry.Amount),
            entries.Where(entry => entry.Kind == CashEntryKind.Expense).Sum(entry => entry.Amount),
            methods,
            activity.Sales.Count,
            activity.Sales.Sum(sale => sale.Total),
            activity.Sales.SelectMany(sale => sale.Payments).Sum(payment => payment.Amount - payment.ReceivedAtSale),
            activity.Refunds);
    }

    /// <summary>Confere a abertura do caixa.</summary>
    public static IReadOnlyList<ValidationIssue> ValidateOpening(CashSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var issues = new List<ValidationIssue>();
        CheckAmount(issues, "cash.opening.amount", "O valor inicial", session.OpeningAmount, allowsZero: true);
        if (session.OpeningAmount > 0 && session.OpeningSource.Length == 0)
        {
            issues.Add(ValidationIssue.Error("cash.opening.source", "Informe de onde veio o dinheiro do troco inicial."));
        }

        Validators.FieldRules.MaxLength(issues, "cash.opening.source.length", "A origem", session.OpeningSource, CashSession.SourceMaxLength);
        Validators.FieldRules.MaxLength(issues, "cash.opening.notes.length", "As observações", session.OpeningNotes, CashSession.NotesMaxLength);
        return issues;
    }

    /// <summary>Confere um reforço, uma sangria ou uma despesa.</summary>
    public static IReadOnlyList<ValidationIssue> ValidateEntry(CashEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var issues = new List<ValidationIssue>();
        if (!Enum.IsDefined(entry.Kind))
        {
            issues.Add(ValidationIssue.Error("cash.entry.kind", "Escolha o tipo de lançamento."));
        }

        CheckAmount(issues, "cash.entry.amount", "O valor", entry.Amount, allowsZero: false);
        if (entry.Kind == CashEntryKind.Expense && entry.Description.Length == 0)
        {
            issues.Add(ValidationIssue.Error("cash.entry.description", "Informe com o que foi a despesa."));
        }

        Validators.FieldRules.MaxLength(issues, "cash.entry.description.length", "A descrição", entry.Description, CashEntry.DescriptionMaxLength);
        return issues;
    }

    /// <summary>Confere o fechamento: o que foi contado e o que fica na gaveta.</summary>
    public static IReadOnlyList<ValidationIssue> ValidateClosing(decimal counted, decimal leftInDrawer, string notes)
    {
        ArgumentNullException.ThrowIfNull(notes);
        var issues = new List<ValidationIssue>();
        CheckAmount(issues, "cash.closing.counted", "O valor contado", counted, allowsZero: true);
        if (leftInDrawer < 0 || leftInDrawer > counted)
        {
            issues.Add(ValidationIssue.Error("cash.closing.left", "O que fica na gaveta vai de R$ 0,00 até o valor contado."));
        }

        Validators.FieldRules.MaxLength(issues, "cash.closing.notes.length", "As observações", notes, CashSession.NotesMaxLength);
        return issues;
    }

    private static void CheckAmount(List<ValidationIssue> issues, string code, string name, decimal amount, bool allowsZero)
    {
        if (amount < 0 || (!allowsZero && amount == 0))
        {
            issues.Add(ValidationIssue.Error(code, $"{name} precisa ser maior que zero."));
        }
        else if (amount > MaxAmount)
        {
            issues.Add(ValidationIssue.Error(code, $"{name} pode ser no máximo {BrazilianFormat.Money(MaxAmount)}."));
        }
        else if (Money.Round(amount) != amount)
        {
            issues.Add(ValidationIssue.Error(code, $"{name} aceita só centavos."));
        }
    }
}
