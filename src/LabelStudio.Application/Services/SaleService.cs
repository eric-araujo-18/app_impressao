using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Interfaces.Storage;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Services;

/// <summary>
/// Registro das vendas da loja. A negociação e o pagamento acontecem fora daqui: nada é cobrado, transmitido nem conferido com bancos, e a
/// situação do pagamento é sempre a que o operador informa.
/// </summary>
public interface ISaleService
{
    Task<PagedResult<Sale>> SearchAsync(SaleFilter filter, PageRequest page, CancellationToken cancellationToken = default);

    Task<SaleSummary> SummarizeAsync(SaleFilter filter, CancellationToken cancellationToken = default);

    Task<Sale?> FindAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Grava a venda e baixa o estoque. Repetir a chamada com a mesma venda não a duplica.</summary>
    Task<OperationResult<Sale>> RegisterAsync(SaleDraft draft, CancellationToken cancellationToken = default);

    Task<OperationResult<Sale>> CancelAsync(int id, string reason, CancellationToken cancellationToken = default);

    Task<OperationResult<Sale>> ReturnAsync(
        int id, IReadOnlyList<ReturnLine> lines, string reason, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="ISaleService"/>
public sealed class SaleService(
    ISaleRepository sales, ICashRepository cash, ISettingsService settings, StoreEvents events, AccessControl access, TimeProvider clock)
    : ISaleService
{
    public const string ClosedRegisterCode = "sale.cash.closed";

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private string RecordName => access.RecordName(Sale.PersonMaxLength);

    private StoreSettings Store => settings.Current.Store;

    public Task<PagedResult<Sale>> SearchAsync(SaleFilter filter, PageRequest page, CancellationToken cancellationToken = default) =>
        sales.SearchAsync(filter, page, cancellationToken);

    public Task<SaleSummary> SummarizeAsync(SaleFilter filter, CancellationToken cancellationToken = default) =>
        sales.SummarizeAsync(filter, cancellationToken);

    public Task<Sale?> FindAsync(int id, CancellationToken cancellationToken = default) => sales.FindAsync(id, cancellationToken);

    public async Task<OperationResult<Sale>> RegisterAsync(SaleDraft draft, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (await access.DemandAsync(AccessRight.RegisterSales, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<Sale>(denied.Issues);
        }

        if (Store.RequiresOpenCashRegister && await cash.GetOpenAsync(cancellationToken) is null)
        {
            return Operation.Failure<Sale>(ClosedRegisterCode, "O caixa está fechado. Abra o caixa antes de registrar vendas.");
        }

        var result = await sales.RegisterAsync(
            new SaleRegistration(
                draft.PublicId,
                [.. draft.Items.Select(item => item.ProductId).Distinct()],
                draft.CustomerId,
                Store.AllowsNegativeStock,
                context => Create(draft, context)),
            cancellationToken);
        NotifyWhenDone(result);
        return result;
    }

    public Task<OperationResult<Sale>> CancelAsync(int id, string reason, CancellationToken cancellationToken = default) =>
        ChangeAsync(AccessRight.CancelSales, id, sale => SaleOperations.Cancel(sale, reason, Now, RecordName), cancellationToken);

    public Task<OperationResult<Sale>> ReturnAsync(
        int id, IReadOnlyList<ReturnLine> lines, string reason, CancellationToken cancellationToken = default) =>
        ChangeAsync(AccessRight.CancelSales, id, sale => SaleOperations.Return(sale, lines, reason, Now, RecordName), cancellationToken);

    private static decimal GetSalePrice(Product product, SaleDraftItem item, DateOnly today) =>
        product.Family?.GetSalePrice(product, today, item.Quantity, item.IsWholesaleChosen) ?? product.Price ?? 0;

    private async Task<OperationResult<Sale>> ChangeAsync(
        AccessRight permission, int id, Func<Sale, SaleChange> change, CancellationToken cancellationToken)
    {
        if (await access.DemandAsync(permission, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<Sale>(denied.Issues);
        }

        var result = await sales.ChangeAsync(id, change, cancellationToken);
        NotifyWhenDone(result);
        return result;
    }

    private void NotifyWhenDone(OperationResult result)
    {
        if (result.Succeeded)
        {
            events.NotifyChanged();
        }
    }

    /// <summary>Monta a venda com os preços do cadastro, nunca com os que vieram da tela.</summary>
    private OperationResult<Sale> Create(SaleDraft draft, SaleContext context)
    {
        var now = clock.GetLocalNow();
        var today = DateOnly.FromDateTime(now.DateTime);
        if (CheckItems(draft, context, today) is { Count: > 0 } unavailable)
        {
            return Operation.Failure<Sale>(unavailable);
        }

        var lines = draft.Items
            .Select(item => (Item: item, Product: context.Products[item.ProductId]))
            .Select(pair => new SaleLine(pair.Item.Quantity, pair.Product.Price ?? 0, GetSalePrice(pair.Product, pair.Item, today), pair.Item.Discount))
            .ToList();
        var issues = SaleCalculator.CheckDiscounts(lines, draft.Discount, Store.MaxDiscountPercent).ToList();
        var authorizedBy = string.Empty;
        if (issues.Exists(issue => issue.Code == SaleCalculator.LimitIssue) && access.IsEnforced && access.Has(AccessRight.AuthorizeDiscounts))
        {
            // Sem usuários cadastrados ninguém pode autorizar, e o limite vale para todos.
            issues.RemoveAll(issue => issue.Code == SaleCalculator.LimitIssue);
            authorizedBy = Limit((access.Authorizer ?? access.User)?.Name ?? access.ActingName);
        }

        if (issues.Count > 0)
        {
            return Operation.Failure<Sale>(issues);
        }

        var totals = SaleCalculator.Calculate(lines, draft.Discount);
        if (totals.Total != draft.ExpectedTotal)
        {
            return Operation.Failure<Sale>(
                "sale.total.changed",
                $"Um preço mudou no cadastro enquanto a venda era montada. O total agora é {BrazilianFormat.Money(totals.Total)}: confira antes de concluir.");
        }

        var sale = new Sale
        {
            PublicId = draft.PublicId,
            CustomerId = context.Customer?.Id,
            CustomerName = context.Customer?.Name ?? Sale.UnidentifiedCustomer,
            SoldAtUtc = now.UtcDateTime,
            Subtotal = totals.Subtotal,
            PromotionDiscount = totals.PromotionDiscount,
            ItemDiscount = totals.ItemDiscount,
            SaleDiscount = totals.SaleDiscount,
            Total = totals.Total,
            Notes = TextCleaner.Paragraph(draft.Notes),
            DiscountAuthorizedBy = authorizedBy,
            RegisteredBy = RecordName,
            Items = [.. draft.Items.Select((item, index) => CreateItem(index, item, context.Products[item.ProductId], lines[index], totals.Lines[index]))],
            Payments = [.. draft.Payments.SelectMany(payment => CreatePayments(payment, today)).Select((payment, index) => Number(payment, index))],
        };
        sale.UpdatePaymentStatus();
        var problems = SaleValidator.Validate(sale);
        return problems.HasErrors() ? Operation.Failure<Sale>(problems) : Operation.Success(sale);
    }

    private List<ValidationIssue> CheckItems(SaleDraft draft, SaleContext context, DateOnly today)
    {
        var issues = new List<ValidationIssue>();
        foreach (var item in draft.Items.DistinctBy(item => item.ProductId))
        {
            if (!context.Products.TryGetValue(item.ProductId, out var product))
            {
                issues.Add(ValidationIssue.Error("sale.product.missing", "Um dos produtos não existe mais no cadastro. Retire-o da venda."));
            }
            else if (!product.IsAvailable)
            {
                issues.Add(ValidationIssue.Error("sale.product.inactive", $"\"{product.FullName}\" está desativado e não pode ser vendido."));
            }
            else if (product.Price is null)
            {
                issues.Add(ValidationIssue.Error("sale.product.price", $"\"{product.FullName}\" está sem preço de venda. Informe-o no cadastro."));
            }
        }

        if (draft.CustomerId is not null && context.Customer is not { IsAnonymized: false })
        {
            issues.Add(ValidationIssue.Error("sale.customer.missing", "Este cliente não existe mais. Escolha outro ou deixe a venda sem cliente."));
        }

        issues.AddRange(draft.Payments
            .Where(payment => !Store.PaymentMethods.Contains(payment.Method))
            .Select(payment => ValidationIssue.Error(
                "payment.method.disabled", $"{payment.Method.ToDisplayName()} não está entre as modalidades aceitas em Configurações.")));
        if (draft.Payments.FirstOrDefault(payment => payment.Method.RequiresCustomer()) is { } deferred && context.Customer is null)
        {
            issues.Add(ValidationIssue.Error(
                "payment.customer.required",
                $"Para vender no {deferred.Method.ToDisplayName().ToLowerInvariant()}, escolha o cliente: é no nome dele que a dívida fica."));
        }

        foreach (var payment in draft.Payments.Where(payment => payment.Method == PaymentMethod.Carne))
        {
            if (payment.Installments is not (>= 1 and <= SalePayment.MaxInstallments))
            {
                issues.Add(ValidationIssue.Error("payment.installments.range", $"O carnê pode ter de 1 a {SalePayment.MaxInstallments} parcelas."));
            }

            if (payment.DueDate < today)
            {
                issues.Add(ValidationIssue.Error("payment.due.past", "O primeiro vencimento do carnê não pode ser antes de hoje."));
            }
        }

        return issues;
    }

    private static string Limit(string name) => name.Length <= Sale.PersonMaxLength ? name : name[..Sale.PersonMaxLength];

    private static SaleItem CreateItem(int index, SaleDraftItem item, Product product, SaleLine line, SaleLineTotals totals) => new()
    {
        Position = index,
        ProductId = product.Id,
        ProductName = product.Name,
        ProductCode = product.Code,
        Size = product.Size,
        Color = product.Color,
        Unit = product.Family?.Unit ?? MeasureUnit.Unit,
        Quantity = item.Quantity,
        ListPrice = line.ListPrice,
        UnitPrice = line.UnitPrice,
        UnitCost = product.Cost,
        IsWholesale = product.Family is { } family && family.AppliesWholesale(item.Quantity, item.IsWholesaleChosen) && line.UnitPrice == family.WholesalePrice,
        Discount = totals.Discount,
        SaleDiscountShare = totals.SaleDiscountShare,
        Total = totals.Total,
    };

    /// <summary>
    /// Parte do pagamento como é gravada. O carnê vira uma parte por parcela, com o vencimento de cada uma; o que fica para depois sem
    /// vencimento combinado vence no dia da venda.
    /// </summary>
    private static IEnumerable<SalePayment> CreatePayments(SalePayment payment, DateOnly today)
    {
        var created = new SalePayment
        {
            Method = payment.Method,
            Amount = Money.Round(payment.Amount),
            ReceivedAmount = Money.Round(payment.ReceivedAmount),
            Installments = payment.Method is PaymentMethod.CreditCard or PaymentMethod.Carne ? payment.Installments ?? 1 : null,
            DueDate = payment.DueDate,
            Reference = TextCleaner.Line(payment.Reference),
            Notes = TextCleaner.Line(payment.Notes),
        };
        if (created.Method == PaymentMethod.Carne)
        {
            return Receivables.SplitInstallments(created, created.DueDate ?? today.AddMonths(1));
        }

        if (created.Outstanding > 0 && created.DueDate is null)
        {
            created.DueDate = today;
        }

        return [created];
    }

    private static SalePayment Number(SalePayment payment, int index)
    {
        payment.Position = index;
        return payment;
    }
}
