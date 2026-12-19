using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Validators;

namespace LabelStudio.Domain.Services;

/// <summary>
/// Parcela a receber: uma parte do pagamento de uma venda que ficou para depois, como cada parcela do carnê, o fiado ou o boleto.
/// </summary>
/// <param name="Sale">Venda da parcela.</param>
/// <param name="Payment">Parte do pagamento.</param>
/// <param name="DueDate">Vencimento; o dia da venda quando não foi informado.</param>
/// <param name="Abated">Quanto uma devolução tirou do valor, sem dinheiro voltar ao cliente.</param>
/// <param name="Open">O que falta receber.</param>
/// <param name="Status">Situação no dia da consulta.</param>
public sealed record Receivable(Sale Sale, SalePayment Payment, DateOnly DueDate, decimal Abated, decimal Open, ReceivableStatus Status)
{
    /// <summary>Valor da parcela depois das devoluções.</summary>
    public decimal Amount => Payment.Amount - Abated;

    public decimal Received => Payment.ReceivedAmount;

    public bool IsOpen => Open > 0;

    public bool IsOverdue => Status == ReceivableStatus.Overdue;

    /// <summary>Recebida em parte e ainda em aberto, vencida ou não.</summary>
    public bool IsPartial => Open > 0 && Received > 0;
}

/// <summary>Uma parcela e quanto dela foi pago.</summary>
/// <param name="SaleId">Venda da parcela.</param>
/// <param name="PaymentId">Parte do pagamento.</param>
/// <param name="Amount">Valor recebido.</param>
public sealed record ReceiptLine(int SaleId, int PaymentId, decimal Amount);

/// <summary>Dados comuns a um recebimento.</summary>
/// <param name="BatchId">Identificador do recebimento; repetir o mesmo não registra de novo.</param>
/// <param name="ReceivedOn">Dia em que o cliente pagou.</param>
/// <param name="Method">Como pagou.</param>
/// <param name="Notes">Observação.</param>
/// <param name="Now">Momento do registro.</param>
/// <param name="Today">Dia de hoje na loja.</param>
/// <param name="User">Quem registrou.</param>
public sealed record ReceiptDetails(Guid BatchId, DateOnly ReceivedOn, PaymentMethod Method, string Notes, DateTime Now, DateOnly Today, string User);

/// <summary>
/// Contas a receber das vendas. O que falta receber de uma venda é sempre <see cref="Sale.Outstanding"/>; as parcelas só mostram como
/// isso se divide. Quando uma devolução abate a dívida sem dinheiro voltar ao cliente, o abatimento sai das últimas parcelas, como se
/// faz com o carnê: o cliente termina de pagar antes.
/// </summary>
public static class Receivables
{
    /// <summary>Divide o valor de uma parte do pagamento em parcelas mensais; os centavos que sobram vão nas primeiras.</summary>
    /// <param name="payment">Parte do pagamento em carnê, com o valor total, a quantidade de parcelas e o primeiro vencimento.</param>
    /// <param name="firstDueDate">Primeiro vencimento; os seguintes caem no mesmo dia dos meses seguintes, ou no último dia do mês.</param>
    public static IReadOnlyList<SalePayment> SplitInstallments(SalePayment payment, DateOnly firstDueDate)
    {
        ArgumentNullException.ThrowIfNull(payment);
        var count = Math.Clamp(payment.Installments ?? 1, 1, SalePayment.MaxInstallments);
        var amounts = Money.Allocate(payment.Amount, [.. Enumerable.Repeat(1m, count)]);
        var received = payment.ReceivedAmount;
        var parts = new List<SalePayment>(count);
        for (var index = 0; index < count; index++)
        {
            // Uma entrada dada no carnê quita as primeiras parcelas.
            var paid = Math.Min(received, amounts[index]);
            received -= paid;
            parts.Add(new SalePayment
            {
                Method = payment.Method,
                Amount = amounts[index],
                ReceivedAmount = paid,
                Installments = count,
                InstallmentNumber = index + 1,
                DueDate = firstDueDate.AddMonths(index),
                Reference = payment.Reference,
                Notes = payment.Notes,
            });
        }

        return parts;
    }

    /// <summary>Datas de vencimento do carnê, para conferir antes de concluir a venda.</summary>
    public static IReadOnlyList<DateOnly> DueDates(DateOnly firstDueDate, int count) =>
        [.. Enumerable.Range(0, Math.Clamp(count, 1, SalePayment.MaxInstallments)).Select(firstDueDate.AddMonths)];

    /// <summary>Diz se a parte do pagamento entra em Contas a receber: ficou para depois ao vender, ou já recebeu algo depois.</summary>
    public static bool IsReceivable(SalePayment payment)
    {
        ArgumentNullException.ThrowIfNull(payment);
        return payment.DueDate is not null || payment.Outstanding > 0 || payment.Receipts.Count > 0 || payment.Method.IsDeferred();
    }

    /// <summary>Parcelas de uma venda, com o que falta de cada uma. Vendas canceladas não têm nada a receber.</summary>
    /// <param name="sale">Venda com os pagamentos e os recebimentos.</param>
    /// <param name="today">Dia de hoje na loja, para saber o que venceu.</param>
    /// <param name="zone">Fuso da loja, para achar o dia da venda.</param>
    public static IReadOnlyList<Receivable> Build(Sale sale, DateOnly today, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(sale);
        ArgumentNullException.ThrowIfNull(zone);
        if (sale.Status == SaleStatus.Cancelled)
        {
            return [];
        }

        var abated = Abatements(sale);
        var soldOn = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(sale.SoldAtUtc, DateTimeKind.Utc), zone));
        return
        [
            .. sale.Payments
                .Where(IsReceivable)
                .OrderBy(payment => payment.DueDate ?? soldOn)
                .ThenBy(payment => payment.Position)
                .Select(payment =>
                {
                    var due = payment.DueDate ?? soldOn;
                    var cut = abated.GetValueOrDefault(payment);
                    var open = Math.Max(0, payment.Outstanding - cut);
                    return new Receivable(sale, payment, due, cut, open, GetStatus(payment, due, open, today));
                }),
        ];
    }

    /// <summary>
    /// Divide um valor entre as parcelas escolhidas, das que vencem antes às que vencem depois, como no "receber por saldo": o que não
    /// quita uma parcela fica nela como pagamento parcial.
    /// </summary>
    public static IReadOnlyList<ReceiptLine> Allocate(IEnumerable<Receivable> receivables, decimal amount)
    {
        ArgumentNullException.ThrowIfNull(receivables);
        var remaining = Money.Round(amount);
        var lines = new List<ReceiptLine>();
        foreach (var receivable in receivables.Where(item => item.IsOpen).OrderBy(item => item.DueDate).ThenBy(item => item.Sale.Number).ThenBy(item => item.Payment.Position))
        {
            if (remaining <= 0)
            {
                break;
            }

            var paid = Math.Min(remaining, receivable.Open);
            lines.Add(new ReceiptLine(receivable.Sale.Id, receivable.Payment.Id, paid));
            remaining -= paid;
        }

        return lines;
    }

    /// <summary>Registra o pagamento de parcelas de uma ou mais vendas.</summary>
    public static SaleChange Receive(IReadOnlyList<Sale> sales, IReadOnlyList<ReceiptLine> lines, ReceiptDetails details, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(sales);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(details);
        if (sales.Any(sale => sale.Payments.Any(payment => payment.Receipts.Any(receipt => receipt.BatchId == details.BatchId))))
        {
            // O mesmo recebimento enviado de novo, por um clique repetido ou uma falha depois de gravar.
            return SaleChange.Done([]);
        }

        var notes = TextCleaner.Line(details.Notes);
        var chosen = lines.Where(line => line.Amount != 0).ToList();
        if (Validate(sales, chosen, details, notes, zone) is { } refusal)
        {
            return refusal;
        }

        foreach (var line in chosen)
        {
            var sale = sales.First(candidate => candidate.Payments.Exists(payment => payment.Id == line.PaymentId));
            var payment = sale.Payments.Single(candidate => candidate.Id == line.PaymentId);
            var amount = Money.Round(line.Amount);
            payment.Receipts.Add(new PaymentReceipt
            {
                BatchId = details.BatchId,
                SaleId = sale.Id,
                SalePaymentId = payment.Id,
                ReceivedOn = details.ReceivedOn,
                RegisteredAtUtc = details.Now,
                Amount = amount,
                Method = details.Method,
                Notes = notes,
                RegisteredBy = details.User,
            });
            payment.ReceivedAmount += amount;
            sale.UpdatePaymentStatus();
        }

        return SaleChange.Done([]);
    }

    /// <summary>Estorna um recebimento lançado por engano, em todas as parcelas que ele quitou. O registro continua, marcado como estornado.</summary>
    public static SaleChange Reverse(IReadOnlyList<Sale> sales, Guid batchId, string reason, DateTime now, string user)
    {
        ArgumentNullException.ThrowIfNull(sales);
        var justification = TextCleaner.Line(reason);
        var receipts = sales
            .SelectMany(sale => sale.Payments.SelectMany(payment => payment.Receipts.Select(receipt => (Sale: sale, Payment: payment, Receipt: receipt))))
            .Where(entry => entry.Receipt.BatchId == batchId)
            .ToList();
        if (receipts.Count == 0)
        {
            return SaleChange.Refused("receipt.missing", "Este recebimento não foi encontrado.");
        }

        if (receipts.TrueForAll(entry => !entry.Receipt.IsActive))
        {
            return SaleChange.Refused("receipt.reversed", "Este recebimento já foi estornado.");
        }

        if (justification.Length == 0)
        {
            return SaleChange.Refused("receipt.reason", "Explique por que o recebimento está sendo estornado.");
        }

        foreach (var group in receipts.Where(entry => entry.Receipt.IsActive).GroupBy(entry => entry.Sale))
        {
            if (group.Key.Status == SaleStatus.Cancelled)
            {
                return SaleChange.Refused("receipt.cancelled", $"A venda {group.Key.NumberText} foi cancelada depois deste recebimento.");
            }

            if (group.Key.NetReceived - group.Sum(entry => entry.Receipt.Amount) < 0)
            {
                return SaleChange.Refused(
                    "receipt.refunded",
                    $"A venda {group.Key.NumberText} teve dinheiro devolvido ao cliente depois deste recebimento, que não pode mais ser estornado.");
            }
        }

        foreach (var (sale, payment, receipt) in receipts.Where(entry => entry.Receipt.IsActive))
        {
            receipt.ReversedAtUtc = now;
            receipt.ReversedBy = user;
            receipt.ReversalReason = justification.Length > Sale.ReasonMaxLength ? justification[..Sale.ReasonMaxLength] : justification;
            payment.ReceivedAmount -= receipt.Amount;
            sale.UpdatePaymentStatus();
        }

        return SaleChange.Done([]);
    }

    private static SaleChange? Validate(IReadOnlyList<Sale> sales, List<ReceiptLine> lines, ReceiptDetails details, string notes, TimeZoneInfo zone)
    {
        if (lines.Count == 0)
        {
            return SaleChange.Refused("receipt.empty", "Informe quanto o cliente pagou.");
        }

        if (!details.Method.CanSettleInstallments())
        {
            return SaleChange.Refused("receipt.method", $"Uma parcela não pode ser paga com {details.Method.ToDisplayName()}. Escolha como o cliente pagou.");
        }

        if (details.ReceivedOn > details.Today)
        {
            return SaleChange.Refused("receipt.future", "O dia do recebimento não pode ser depois de hoje.");
        }

        if (notes.Length > PaymentReceipt.NotesMaxLength)
        {
            return SaleChange.Refused("receipt.notes.length", $"A observação pode ter no máximo {PaymentReceipt.NotesMaxLength} caracteres.");
        }

        if (SaleValidator.ContainsCardNumber(notes))
        {
            return SaleChange.Refused("payment.card.forbidden", "Parece haver um número de cartão na observação. Por segurança ele não pode ser guardado: apague-o.");
        }

        if (lines.DistinctBy(line => line.PaymentId).Count() != lines.Count)
        {
            return SaleChange.Refused("receipt.repeated", "A mesma parcela aparece mais de uma vez no recebimento.");
        }

        var open = sales.SelectMany(sale => Build(sale, details.Today, zone)).ToDictionary(receivable => receivable.Payment.Id);
        foreach (var line in lines)
        {
            if (sales.FirstOrDefault(sale => sale.Payments.Exists(payment => payment.Id == line.PaymentId)) is not { } sale)
            {
                return SaleChange.Refused("receipt.missing", "Uma das parcelas não existe mais.");
            }

            if (sale.Status == SaleStatus.Cancelled)
            {
                return SaleChange.Refused("receipt.cancelled", $"A venda {sale.NumberText} foi cancelada; não há o que receber.");
            }

            var amount = Money.Round(line.Amount);
            var available = open.TryGetValue(line.PaymentId, out var receivable) ? receivable.Open : 0;
            if (amount <= 0 || amount > available)
            {
                var name = receivable is null ? $"da venda {sale.NumberText}" : Describe(receivable);
                return SaleChange.Refused(
                    "receipt.range",
                    available > 0
                        ? $"Da parcela {name} faltam {BrazilianFormat.Money(available)}. O valor recebido não pode passar disso."
                        : $"A parcela {name} já está paga.");
            }

            if (details.ReceivedOn < DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(sale.SoldAtUtc, DateTimeKind.Utc), zone)))
            {
                return SaleChange.Refused("receipt.early", $"O dia do recebimento não pode ser antes da venda {sale.NumberText}.");
            }
        }

        return null;
    }

    /// <summary>Parcela como o cliente a conhece, como "2/3 da venda 000012".</summary>
    public static string Describe(Receivable receivable)
    {
        ArgumentNullException.ThrowIfNull(receivable);
        return receivable.Payment.IsInstallment
            ? $"{receivable.Payment.InstallmentText} da venda {receivable.Sale.NumberText}"
            : $"da venda {receivable.Sale.NumberText}";
    }

    private static ReceivableStatus GetStatus(SalePayment payment, DateOnly due, decimal open, DateOnly today) => open switch
    {
        0 when payment.ReceivedAmount == 0 => ReceivableStatus.Waived,
        0 => ReceivableStatus.Received,
        _ when due < today => ReceivableStatus.Overdue,
        _ when payment.ReceivedAmount > 0 => ReceivableStatus.Partial,
        _ => ReceivableStatus.OnTime,
    };

    /// <summary>
    /// Quanto as devoluções tiraram de cada parte do pagamento. A diferença entre o que falta nas partes e o que falta na venda é o que as
    /// devoluções abateram, e sai das últimas.
    /// </summary>
    private static Dictionary<SalePayment, decimal> Abatements(Sale sale)
    {
        var excess = sale.Payments.Sum(payment => Math.Max(0, payment.Outstanding)) - sale.Outstanding;
        var abatements = new Dictionary<SalePayment, decimal>(ReferenceEqualityComparer.Instance);
        foreach (var payment in sale.Payments.OrderByDescending(payment => payment.Position))
        {
            var cut = Math.Min(Math.Max(0, payment.Outstanding), Math.Max(0, excess));
            excess -= cut;
            abatements[payment] = cut;
        }

        return abatements;
    }
}
