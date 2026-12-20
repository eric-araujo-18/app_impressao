using System.Globalization;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using ProductColumns = LabelStudio.Application.Exchange.ImportFields.Product;

namespace LabelStudio.Application.Exchange;

/// <summary>O que exportar e, quando vem de uma tela, os mesmos filtros que ela mostra.</summary>
/// <param name="Kind">O que exportar.</param>
public sealed record ExportRequest(ExportKind Kind)
{
    /// <summary>Dias incluídos, nas exportações que pedem período e não trazem um filtro próprio.</summary>
    public DateRange Period { get; init; } = new();

    /// <summary>Produtos ou estoque, como na tela.</summary>
    public CatalogFilter? Catalog { get; init; }

    public MovementFilter? Movements { get; init; }

    public SaleFilter? Sales { get; init; }

    /// <summary>Pesquisa de clientes.</summary>
    public string? CustomerText { get; init; }

    public ReceivableFilter? Receivables { get; init; }

    public SupplierFilter? Suppliers { get; init; }

    public PayableFilter? Payables { get; init; }

    /// <summary>Nome do arquivo sem a extensão; nulo usa o título e o período.</summary>
    public string? FileName { get; init; }
}

/// <summary>
/// Exportação em pastas de trabalho do Excel (.xlsx), com valores e datas que o Excel soma e filtra. Produtos, categorias e clientes saem com
/// os mesmos cabeçalhos da importação, para voltar a ser importados; custos só saem para quem pode vê-los.
/// </summary>
public interface IExportService
{
    /// <summary>Verdadeiro para as exportações que pedem um período.</summary>
    static bool UsesPeriod(ExportKind kind) => kind >= ExportKind.Movements && kind != ExportKind.Suppliers;

    /// <param name="kind">O que exportar.</param>
    /// <param name="period">Dias incluídos, nas exportações que pedem período.</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    Task<OperationResult<XlsxFile>> ExportAsync(ExportKind kind, DateRange period, CancellationToken cancellationToken = default);

    /// <summary>Exporta o que uma tela mostra, com os filtros dela.</summary>
    Task<OperationResult<XlsxFile>> ExportAsync(ExportRequest request, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IExportService"/>
public sealed class ExportService(
    ICatalogRepository catalog,
    ICategoryRepository categories,
    ICustomerRepository customers,
    IStockRepository stock,
    ISaleRepository sales,
    ICashRepository cash,
    IReceivableService receivables,
    ISupplierService suppliers,
    IPayableService payables,
    AccessControl access,
    TimeProvider clock) : IExportService
{
    public static string GetTitle(ExportKind kind) => kind switch
    {
        ExportKind.Categories => "Categorias",
        ExportKind.Customers => "Clientes",
        ExportKind.Stock => "Estoque",
        ExportKind.Movements => "Movimentações",
        ExportKind.Sales => "Vendas",
        ExportKind.SaleItems => "Itens vendidos",
        ExportKind.Payments => "Pagamentos",
        ExportKind.Suppliers => "Fornecedores",
        ExportKind.Receivables => "Contas a receber",
        ExportKind.Receipts => "Recebimentos",
        ExportKind.CashSessions => "Caixas",
        ExportKind.CashEntries => "Lançamentos do caixa",
        ExportKind.Payables => "Contas a pagar",
        ExportKind.PayablePayments => "Contas pagas",
        ExportKind.Purchases => "Compras",
        _ => "Produtos",
    };

    public Task<OperationResult<XlsxFile>> ExportAsync(ExportKind kind, DateRange period, CancellationToken cancellationToken = default) =>
        ExportAsync(new ExportRequest(kind) { Period = period }, cancellationToken);

    public async Task<OperationResult<XlsxFile>> ExportAsync(ExportRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await access.DemandAsync(AccessRight.ExchangeData, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<XlsxFile>(denied.Issues);
        }

        // As contas e o caixa da loja só saem para quem cuida deles.
        AccessRight? owner = request.Kind switch
        {
            ExportKind.Payables or ExportKind.PayablePayments => AccessRight.ManagePayables,
            ExportKind.CashSessions or ExportKind.CashEntries => AccessRight.OperateCashRegister,
            _ => null,
        };
        if (owner is { } right && await access.DemandAsync(right, cancellationToken) is { Succeeded: false } hidden)
        {
            return Operation.Failure<XlsxFile>(hidden.Issues);
        }

        var period = GetPeriod(request);
        var showsCosts = access.Has(AccessRight.ViewCosts);
        var sheet = request.Kind switch
        {
            ExportKind.Categories => await ExportCategoriesAsync(cancellationToken),
            ExportKind.Customers => await ExportCustomersAsync(request.CustomerText, cancellationToken),
            ExportKind.Stock => await ExportStockAsync(request.Catalog, showsCosts, cancellationToken),
            ExportKind.Movements => await ExportMovementsAsync(request.Movements ?? new MovementFilter { Period = period }, showsCosts, cancellationToken),
            ExportKind.Sales => ExportSales(await GetSalesAsync(request.Sales ?? new SaleFilter { Period = period }, cancellationToken)),
            ExportKind.SaleItems => ExportItems(await GetSalesAsync(request.Sales ?? new SaleFilter { Period = period }, cancellationToken), showsCosts),
            ExportKind.Payments => ExportPayments(await GetSalesAsync(request.Sales ?? new SaleFilter { Period = period }, cancellationToken)),
            ExportKind.Suppliers => await ExportSuppliersAsync(request.Suppliers ?? new SupplierFilter { IsActive = null }, cancellationToken),
            ExportKind.Receivables => await ExportReceivablesAsync(
                request.Receivables ?? new ReceivableFilter { View = ReceivableView.All, Due = period }, cancellationToken),
            ExportKind.Receipts => await ExportReceiptsAsync(period, cancellationToken),
            ExportKind.CashSessions => await ExportCashSessionsAsync(period, cancellationToken),
            ExportKind.CashEntries => await ExportCashEntriesAsync(period, cancellationToken),
            ExportKind.Payables => await ExportPayablesAsync(request.Payables ?? new PayableFilter { View = PayableView.All, Period = period }, cancellationToken),
            ExportKind.PayablePayments => await ExportPayablePaymentsAsync(period, request.Payables, cancellationToken),
            ExportKind.Purchases => await ExportPurchasesAsync(
                request.Movements ?? new MovementFilter { Kind = StockMovementKind.Purchase, Period = period }, showsCosts, cancellationToken),
            _ => await ExportProductsAsync(request.Catalog, showsCosts, cancellationToken),
        };
        sheet.Title = GetTitle(request.Kind);
        return Operation.Success(sheet.ToFile(request.FileName ?? GetFileName(request.Kind, period)));
    }

    /// <summary>Dias incluídos: os do filtro da tela, quando ele veio, ou o período pedido.</summary>
    private static DateRange GetPeriod(ExportRequest request) => request.Kind switch
    {
        ExportKind.Movements or ExportKind.Purchases when request.Movements is { } filter => filter.Period,
        ExportKind.Sales or ExportKind.SaleItems or ExportKind.Payments when request.Sales is { } filter => filter.Period,
        ExportKind.Receivables when request.Receivables is { } filter => filter.Due,
        ExportKind.Payables when request.Payables is { } filter => filter.Period,
        ExportKind.PayablePayments when request.Payables is { DateKind: PayableDate.Paid } filter => filter.Period,
        _ => request.Period,
    };

    private string GetFileName(ExportKind kind, DateRange period)
    {
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var days = !IExportService.UsesPeriod(kind) ? $"{today:yyyy-MM-dd}"
            : period is { From: { } from, To: { } to } ? $"{from:yyyy-MM-dd} a {to:yyyy-MM-dd}"
            : period.From is { } start ? $"desde {start:yyyy-MM-dd}"
            : $"até {period.To ?? today:yyyy-MM-dd}";
        return $"{GetTitle(kind)} {days}";
    }

    private string Moment(DateTime utc) => CsvValues.DateTime(utc, clock.LocalTimeZone);

    private string Moment(DateTime? utc) => utc is { } value ? Moment(value) : string.Empty;

    private DateOnly Today() => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    private static string Count(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>Dias de atraso de quem venceu e não foi pago; vazio para o resto.</summary>
    private static string Late(DateOnly due, DateOnly today, bool isOverdue) => isOverdue ? Count(today.DayNumber - due.DayNumber) : string.Empty;

    private async Task<XlsxSheet> ExportProductsAsync(CatalogFilter? filter, bool showsCosts, CancellationToken cancellationToken)
    {
        var fields = ProductColumns.All.Where(field => showsCosts || !field.IsCost).ToList();
        var sheet = new XlsxSheet([.. fields.Select(field => field.Name)]);
        var families = (await catalog.SearchAsync(filter ?? new CatalogFilter(), PageRequest.All, cancellationToken)).Items;
        foreach (var family in families)
        {
            foreach (var variation in family.Variations)
            {
                var values = new Dictionary<string, string>
                {
                    [ProductColumns.Id] = variation.PublicId.ToString(),
                    [ProductColumns.Code] = family.Code,
                    [ProductColumns.Name] = family.Name,
                    [ProductColumns.Category] = family.Category is { } category
                        ? category.Parent is { } parent ? $"{parent.Name} > {category.Name}" : category.Name
                        : string.Empty,
                    [ProductColumns.Brand] = family.Brand,
                    [ProductColumns.Manufacturer] = family.Manufacturer,
                    [ProductColumns.Supplier] = family.Supplier,
                    [ProductColumns.Unit] = family.Unit.ToDisplayName(),
                    [ProductColumns.Description] = family.Description,
                    [ProductColumns.Cost] = CsvValues.Money(family.Cost),
                    [ProductColumns.Price] = CsvValues.Money(family.Price),
                    [ProductColumns.PromotionalPrice] = CsvValues.Money(family.PromotionalPrice),
                    [ProductColumns.WholesalePrice] = CsvValues.Money(family.WholesalePrice),
                    [ProductColumns.WholesaleMinimum] = family.WholesaleMinimum > 0 ? CsvValues.Quantity(family.WholesaleMinimum) : string.Empty,
                    [ProductColumns.PromotionStart] = CsvValues.Date(family.PromotionStartsOn),
                    [ProductColumns.PromotionEnd] = CsvValues.Date(family.PromotionEndsOn),
                    [ProductColumns.Minimum] = CsvValues.Quantity(family.MinimumStock),
                    [ProductColumns.Maximum] = CsvValues.Quantity(family.MaximumStock),
                    [ProductColumns.Location] = family.Location,
                    [ProductColumns.Weight] = CsvValues.Quantity(family.WeightKg),
                    [ProductColumns.Dimensions] = family.Dimensions,
                    [ProductColumns.Notes] = family.Notes,
                    [ProductColumns.IsActive] = CsvValues.Bool(family.IsActive),
                    [ProductColumns.Size] = variation.Size,
                    [ProductColumns.Color] = variation.Color,
                    [ProductColumns.VariationCode] = variation.Code,
                    [ProductColumns.Barcode] = variation.Barcode,
                    [ProductColumns.VariationPrice] = variation.HasOwnPrice ? CsvValues.Money(variation.Price) : string.Empty,
                    [ProductColumns.VariationCost] = variation.HasOwnCost ? CsvValues.Money(variation.Cost) : string.Empty,
                    [ProductColumns.VariationMinimum] = variation.HasOwnMinimumStock ? CsvValues.Quantity(variation.MinimumStock) : string.Empty,
                    [ProductColumns.VariationActive] = CsvValues.Bool(variation.IsActive),
                    [ProductColumns.Stock] = CsvValues.Quantity(variation.Stock),
                };
                sheet.Add([.. fields.Select(field => values[field.Key])]);
            }
        }

        return sheet;
    }

    private async Task<XlsxSheet> ExportCategoriesAsync(CancellationToken cancellationToken)
    {
        var sheet = new XlsxSheet([.. ImportFields.Category.All.Select(field => field.Name)]);
        foreach (var category in await categories.GetAllAsync(cancellationToken))
        {
            sheet.Add(category.Name, category.Parent?.Name ?? string.Empty, CsvValues.Bool(category.IsActive));
        }

        return sheet;
    }

    private async Task<XlsxSheet> ExportCustomersAsync(string? text, CancellationToken cancellationToken)
    {
        var sheet = new XlsxSheet([.. ImportFields.Customer.All.Select(field => field.Name)]);
        foreach (var customer in (await customers.SearchAsync(text, PageRequest.All, cancellationToken)).Items)
        {
            sheet.Add(
                customer.Kind.ToDisplayName(),
                customer.Name,
                TaxDocument.Format(customer.Document),
                BrazilianFormat.Phone(customer.Phone),
                BrazilianFormat.Phone(customer.WhatsApp),
                customer.Email,
                CsvValues.Date(customer.BirthDate),
                BrazilianFormat.PostalCode(customer.PostalCode),
                customer.State,
                customer.City,
                customer.District,
                customer.Street,
                customer.StreetNumber,
                customer.Complement,
                customer.Notes);
        }

        return sheet;
    }

    /// <summary>Posição do estoque. Saldos negativos são pendências de contagem e não entram no valor.</summary>
    private async Task<XlsxSheet> ExportStockAsync(CatalogFilter? filter, bool showsCosts, CancellationToken cancellationToken)
    {
        List<string> headers = ["Código", "Produto", "Tamanho", "Cor", "Categoria", "Unidade", "Saldo", "Estoque mínimo", "Situação"];
        if (showsCosts)
        {
            headers.AddRange(["Custo", "Valor a custo"]);
        }

        headers.AddRange(["Preço de venda", "Valor a venda", "Ativo"]);
        var sheet = new XlsxSheet(headers);
        var variations = filter is null
            ? (await catalog.SearchAsync(new CatalogFilter(), PageRequest.All, cancellationToken)).Items
                .SelectMany(family => family.Variations.Select(variation => (Family: family, Variation: variation)))
            : (await catalog.SearchVariationsAsync(filter, PageRequest.All, cancellationToken)).Items
                .Where(variation => variation.Family is not null)
                .Select(variation => (Family: variation.Family!, Variation: variation));
        foreach (var (family, variation) in variations)
        {
            var counted = Math.Max(0, variation.Stock);
            List<string> cells =
            [
                variation.Code,
                family.Name,
                variation.Size,
                variation.Color,
                family.Category?.FullName ?? string.Empty,
                family.Unit.ToAbbreviation(),
                CsvValues.Quantity(variation.Stock),
                CsvValues.Quantity(variation.MinimumStock),
                ProductFamily.GetStockLevel(variation.Stock, variation.MinimumStock).ToDisplayName(),
            ];
            if (showsCosts)
            {
                cells.AddRange([CsvValues.Money(variation.Cost), CsvValues.Money(variation.Cost is { } cost ? Money.Round(counted * cost) : null)]);
            }

            cells.AddRange(
            [
                CsvValues.Money(variation.Price),
                CsvValues.Money(variation.Price is { } price ? Money.Round(counted * price) : null),
                CsvValues.Bool(variation.IsActive && family.IsActive),
            ]);
            sheet.Add(cells);
        }

        return sheet;
    }

    private async Task<XlsxSheet> ExportMovementsAsync(MovementFilter filter, bool showsCosts, CancellationToken cancellationToken)
    {
        List<string> headers =
        [
            "Data", "Código", "Produto", "Tamanho", "Cor", "Tipo", "Origem", "Quantidade", "Saldo depois", "Motivo", "Nº da NF", "Venda", "Observações",
            "Registrado por", "Fornecedor",
        ];
        if (showsCosts)
        {
            headers.Add("Custo unitário");
        }

        var sheet = new XlsxSheet(headers);
        var movements = (await stock.GetMovementsAsync(filter, PageRequest.All, cancellationToken)).Items;
        foreach (var movement in movements.Reverse())
        {
            List<string> cells =
            [
                Moment(movement.OccurredAtUtc),
                movement.Product?.Code ?? string.Empty,
                movement.Product?.Name ?? string.Empty,
                movement.Product?.Size ?? string.Empty,
                movement.Product?.Color ?? string.Empty,
                movement.Kind.ToDisplayName(),
                movement.Origin.ToDisplayName(),
                CsvValues.Quantity(movement.Quantity),
                CsvValues.Quantity(movement.Balance),
                movement.Reason,
                movement.Document,
                movement.Sale?.NumberText ?? string.Empty,
                movement.Notes,
                movement.RegisteredBy,
                movement.Supplier?.Name ?? string.Empty,
            ];
            if (showsCosts)
            {
                cells.Add(CsvValues.Money(movement.UnitCost));
            }

            sheet.Add(cells);
        }

        return sheet;
    }

    /// <summary>Vendas escolhidas, da mais antiga para a mais recente, com itens e pagamentos.</summary>
    private async Task<IEnumerable<Sale>> GetSalesAsync(SaleFilter filter, CancellationToken cancellationToken) =>
        (await sales.SearchAsync(filter, PageRequest.All, cancellationToken)).Items.Reverse();

    private XlsxSheet ExportSales(IEnumerable<Sale> list)
    {
        var sheet = new XlsxSheet(
        [
            "Venda", "Data", "Cliente", "Situação", "Pagamento", "Peças", "Subtotal", "Desconto de promoção", "Desconto nos itens", "Desconto na venda",
            "Total", "Devolvido", "Reembolsado", "Recebido", "A receber", "Registrada por", "Desconto autorizado por", "Cancelada em", "Cancelada por",
            "Motivo do cancelamento", "Observações",
        ]);
        foreach (var sale in list)
        {
            sheet.Add(
                sale.NumberText,
                Moment(sale.SoldAtUtc),
                sale.CustomerName,
                sale.Status.ToDisplayName(),
                sale.PaymentStatus.ToDisplayName(),
                CsvValues.Quantity(sale.Items.Sum(item => item.Quantity)),
                CsvValues.Money(sale.Subtotal),
                CsvValues.Money(sale.PromotionDiscount),
                CsvValues.Money(sale.ItemDiscount),
                CsvValues.Money(sale.SaleDiscount),
                CsvValues.Money(sale.Total),
                CsvValues.Money(sale.ReturnedTotal),
                CsvValues.Money(sale.RefundedTotal),
                CsvValues.Money(sale.NetReceived),
                CsvValues.Money(sale.Outstanding),
                sale.RegisteredBy,
                sale.DiscountAuthorizedBy,
                sale.CancelledAtUtc is { } cancelled ? Moment(cancelled) : string.Empty,
                sale.CancelledBy,
                sale.CancellationReason,
                sale.Notes);
        }

        return sheet;
    }

    private XlsxSheet ExportItems(IEnumerable<Sale> list, bool showsCosts)
    {
        List<string> headers =
        [
            "Venda", "Data", "Situação da venda", "Código", "Produto", "Tamanho", "Cor", "Unidade", "Quantidade", "Preço de tabela", "Preço unitário",
            "Desconto no item", "Parte do desconto da venda", "Total",
        ];
        if (showsCosts)
        {
            headers.AddRange(["Custo unitário", "Custo total"]);
        }

        headers.AddRange(["Quantidade devolvida", "Valor devolvido"]);
        var sheet = new XlsxSheet(headers);
        foreach (var sale in list)
        {
            foreach (var item in sale.Items)
            {
                List<string> cells =
                [
                    sale.NumberText,
                    Moment(sale.SoldAtUtc),
                    sale.Status.ToDisplayName(),
                    item.ProductCode,
                    item.ProductName,
                    item.Size,
                    item.Color,
                    item.Unit.ToAbbreviation(),
                    CsvValues.Quantity(item.Quantity),
                    CsvValues.Money(item.ListPrice),
                    CsvValues.Money(item.UnitPrice),
                    CsvValues.Money(item.Discount),
                    CsvValues.Money(item.SaleDiscountShare),
                    CsvValues.Money(item.Total),
                ];
                if (showsCosts)
                {
                    cells.AddRange([CsvValues.Money(item.UnitCost), CsvValues.Money(item.UnitCost is { } cost ? Money.Round(cost * item.Quantity) : null)]);
                }

                cells.AddRange([CsvValues.Quantity(item.ReturnedQuantity), CsvValues.Money(item.ReturnedAmount)]);
                sheet.Add(cells);
            }
        }

        return sheet;
    }

    /// <summary>Pagamentos informados pelo operador. Só modalidade, valores e referência: nenhum dado de cartão é guardado.</summary>
    private XlsxSheet ExportPayments(IEnumerable<Sale> list)
    {
        var sheet = new XlsxSheet(
        [
            "Venda", "Data", "Cliente", "Situação da venda", "Modalidade", "Valor", "Recebido", "Parcelas", "Valor da parcela", "Vencimento",
            "Referência", "Observações",
        ]);
        foreach (var sale in list)
        {
            foreach (var payment in sale.Payments)
            {
                sheet.Add(
                    sale.NumberText,
                    Moment(sale.SoldAtUtc),
                    sale.CustomerName,
                    sale.Status.ToDisplayName(),
                    payment.Method.ToDisplayName(),
                    CsvValues.Money(payment.Amount),
                    CsvValues.Money(payment.ReceivedAmount),
                    payment.Installments?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                    CsvValues.Money(payment.InstallmentAmount),
                    CsvValues.Date(payment.DueDate),
                    payment.Reference,
                    payment.Notes);
            }
        }

        return sheet;
    }

    private async Task<XlsxSheet> ExportSuppliersAsync(SupplierFilter filter, CancellationToken cancellationToken)
    {
        // Quanto se deve a cada fornecedor só sai para quem cuida das contas a pagar.
        var showsDebts = access.Has(AccessRight.ManagePayables);
        List<string> headers =
        [
            "Nome", "Razão social", "CNPJ ou CPF", "Contato", "Telefone", "WhatsApp", "E-mail", "Endereço", "Cidade", "UF", "Condições de pagamento",
            "Prazo de entrega (dias)", "Produtos", "Última compra",
        ];
        if (showsDebts)
        {
            headers.AddRange(["A pagar", "Vencido"]);
        }

        headers.AddRange(["Ativo", "Observações"]);
        var sheet = new XlsxSheet(headers);
        foreach (var summary in (await suppliers.SearchAsync(filter, PageRequest.All, cancellationToken)).Items)
        {
            var supplier = summary.Supplier;
            List<string> cells =
            [
                supplier.Name,
                supplier.CompanyName,
                TaxDocument.Format(supplier.Document),
                supplier.ContactName,
                BrazilianFormat.Phone(supplier.Phone),
                BrazilianFormat.Phone(supplier.WhatsApp),
                supplier.Email,
                supplier.Address,
                supplier.City,
                supplier.State,
                supplier.PaymentTerms,
                Count(supplier.LeadTimeDays),
                Count(summary.ProductCount),
                Moment(summary.LastPurchaseUtc),
            ];
            if (showsDebts)
            {
                cells.AddRange([CsvValues.Money(summary.Open), CsvValues.Money(summary.Overdue)]);
            }

            cells.AddRange([CsvValues.Bool(supplier.IsActive), supplier.Notes]);
            sheet.Add(cells);
        }

        return sheet;
    }

    /// <summary>Parcelas a receber, com o que já foi pago e o que falta, na ordem de vencimento.</summary>
    private async Task<XlsxSheet> ExportReceivablesAsync(ReceivableFilter filter, CancellationToken cancellationToken)
    {
        var sheet = new XlsxSheet(
        [
            "Vencimento", "Venda", "Data da venda", "Cliente", "Forma", "Parcela", "Valor", "Abatido em devolução", "Recebido", "Em aberto", "Situação",
            "Dias de atraso", "Último recebimento", "Referência", "Observações",
        ]);
        var today = Today();
        var list = await receivables.SearchAsync(filter, cancellationToken);
        foreach (var item in list.Items.OrderBy(item => item.DueDate).ThenBy(item => item.Sale.Number).ThenBy(item => item.Payment.Position))
        {
            var lastReceipt = item.Payment.Receipts.Where(receipt => receipt.IsActive).Select(receipt => (DateOnly?)receipt.ReceivedOn).Max();
            sheet.Add(
                CsvValues.Date(item.DueDate),
                item.Sale.NumberText,
                Moment(item.Sale.SoldAtUtc),
                item.Sale.CustomerName,
                item.Payment.Method.ToDisplayName(),
                item.Payment.InstallmentText,
                CsvValues.Money(item.Amount),
                CsvValues.Money(item.Abated),
                CsvValues.Money(item.Received),
                CsvValues.Money(item.Open),
                item.Status.ToDisplayName(),
                Late(item.DueDate, today, item.IsOverdue),
                CsvValues.Date(lastReceipt),
                item.Payment.Reference,
                item.Payment.Notes);
        }

        return sheet;
    }

    /// <summary>Pagamentos de parcelas recebidos no período, inclusive os estornados, que ficam marcados.</summary>
    private async Task<XlsxSheet> ExportReceiptsAsync(DateRange period, CancellationToken cancellationToken)
    {
        var sheet = new XlsxSheet(
        [
            "Recebido em", "Registrado em", "Venda", "Cliente", "Parcela", "Vencimento", "Forma", "Valor", "Situação", "Estornado em", "Estornado por",
            "Motivo do estorno", "Observações", "Registrado por",
        ]);
        var found = await sales.GetReceivablesAsync(new ReceivableFilter { View = ReceivableView.All }, cancellationToken);
        var lines = found
            .SelectMany(sale => sale.Payments.SelectMany(payment => payment.Receipts.Select(receipt => (Sale: sale, Payment: payment, Receipt: receipt))))
            .Where(line => period.Contains(line.Receipt.ReceivedOn))
            .OrderBy(line => line.Receipt.ReceivedOn)
            .ThenBy(line => line.Receipt.Id);
        foreach (var (sale, payment, receipt) in lines)
        {
            sheet.Add(
                CsvValues.Date(receipt.ReceivedOn),
                Moment(receipt.RegisteredAtUtc),
                sale.NumberText,
                sale.CustomerName,
                payment.InstallmentText,
                CsvValues.Date(payment.DueDate),
                receipt.Method.ToDisplayName(),
                CsvValues.Money(receipt.Amount),
                receipt.IsActive ? "Valendo" : "Estornado",
                Moment(receipt.ReversedAtUtc),
                receipt.ReversedBy,
                receipt.ReversalReason,
                receipt.Notes,
                receipt.RegisteredBy);
        }

        return sheet;
    }

    /// <summary>Caixas abertos no período, do mais antigo para o mais recente.</summary>
    private async Task<IEnumerable<CashSession>> GetSessionsAsync(DateRange period, CancellationToken cancellationToken)
    {
        var zone = clock.LocalTimeZone;
        var found = await cash.GetHistoryAsync(PageRequest.All, period.GetStartUtc(zone), period.GetEndUtc(zone), cancellationToken);
        return found.Items.Reverse();
    }

    private async Task<XlsxSheet> ExportCashSessionsAsync(DateRange period, CancellationToken cancellationToken)
    {
        var sheet = new XlsxSheet(
        [
            "Caixa", "Situação", "Aberto em", "Aberto por", "Troco inicial", "Origem do troco", "Reforços", "Sangrias", "Despesas", "Fechado em",
            "Fechado por", "Esperado na gaveta", "Contado", "Diferença", "Ficou na gaveta", "Observações da abertura", "Observações do fechamento",
        ]);
        foreach (var session in await GetSessionsAsync(period, cancellationToken))
        {
            sheet.Add(
                session.NumberText,
                session.IsOpen ? "Aberto" : "Fechado",
                Moment(session.OpenedAtUtc),
                session.OpenedBy,
                CsvValues.Money(session.OpeningAmount),
                session.OpeningSource,
                CsvValues.Money(Sum(session, CashEntryKind.Addition)),
                CsvValues.Money(Sum(session, CashEntryKind.Withdrawal)),
                CsvValues.Money(Sum(session, CashEntryKind.Expense)),
                Moment(session.ClosedAtUtc),
                session.ClosedBy,
                CsvValues.Money(session.ExpectedAmount),
                CsvValues.Money(session.CountedAmount),
                CsvValues.Money(session.Difference),
                CsvValues.Money(session.LeftInDrawer),
                session.OpeningNotes,
                session.ClosingNotes);
        }

        return sheet;

        static decimal Sum(CashSession session, CashEntryKind kind) =>
            session.Entries.Where(entry => entry.Kind == kind).Sum(entry => entry.Amount);
    }

    /// <summary>Reforços, sangrias e despesas dos caixas abertos no período.</summary>
    private async Task<XlsxSheet> ExportCashEntriesAsync(DateRange period, CancellationToken cancellationToken)
    {
        var sheet = new XlsxSheet(["Data", "Caixa", "Tipo", "Valor", "Descrição", "Registrado por"]);
        foreach (var session in await GetSessionsAsync(period, cancellationToken))
        {
            foreach (var entry in session.Entries.OrderBy(entry => entry.OccurredAtUtc).ThenBy(entry => entry.Id))
            {
                sheet.Add(
                    Moment(entry.OccurredAtUtc),
                    session.NumberText,
                    entry.Kind.ToDisplayName(),
                    CsvValues.Money(entry.Amount),
                    entry.Description,
                    entry.RegisteredBy);
            }
        }

        return sheet;
    }

    private async Task<XlsxSheet> ExportPayablesAsync(PayableFilter filter, CancellationToken cancellationToken)
    {
        var sheet = new XlsxSheet(
        [
            "Vencimento", "Fornecedor", "Categoria", "Descrição", "Documento", "Parcela", "Valor", "Pago", "Em aberto", "Situação", "Dias de atraso",
            "Último pagamento", "Lançada em", "Lançada por", "Cancelada em", "Cancelada por", "Motivo do cancelamento", "Observações",
        ]);
        var list = await payables.SearchAsync(filter, cancellationToken);
        foreach (var payable in list.Items)
        {
            var lastPayment = payable.Payments.Where(payment => payment.IsActive).Select(payment => (DateOnly?)payment.PaidOn).Max();
            sheet.Add(
                CsvValues.Date(payable.DueOn),
                payable.SupplierName,
                payable.Category.ToDisplayName(),
                payable.Description,
                payable.Document,
                payable.InstallmentText,
                CsvValues.Money(payable.Amount),
                CsvValues.Money(payable.Paid),
                CsvValues.Money(payable.Open),
                payable.GetStatus(list.Today).ToDisplayName(),
                Late(payable.DueOn, list.Today, payable.IsOverdue(list.Today)),
                CsvValues.Date(lastPayment),
                Moment(payable.CreatedAtUtc),
                payable.RegisteredBy,
                Moment(payable.CancelledAtUtc),
                payable.CancelledBy,
                payable.CancellationReason,
                payable.Notes);
        }

        return sheet;
    }

    /// <summary>Pagamentos de contas feitos no período, inclusive os estornados, que ficam marcados.</summary>
    private async Task<XlsxSheet> ExportPayablePaymentsAsync(DateRange period, PayableFilter? filter, CancellationToken cancellationToken)
    {
        var sheet = new XlsxSheet(
        [
            "Pago em", "Registrado em", "Fornecedor", "Categoria", "Descrição", "Documento", "Parcela", "Vencimento", "Forma", "Valor",
            "Saiu da gaveta do caixa", "Situação", "Estornado em", "Estornado por", "Motivo do estorno", "Observações", "Registrado por",
        ]);
        var search = (filter ?? new PayableFilter()) with { View = PayableView.All, DateKind = PayableDate.Paid, Period = period };
        var list = await payables.SearchAsync(search, cancellationToken);
        var lines = list.Items
            .SelectMany(payable => payable.Payments.Select(payment => (Payable: payable, Payment: payment)))
            .Where(line => period.Contains(line.Payment.PaidOn))
            .OrderBy(line => line.Payment.PaidOn)
            .ThenBy(line => line.Payment.Id);
        foreach (var (payable, payment) in lines)
        {
            sheet.Add(
                CsvValues.Date(payment.PaidOn),
                Moment(payment.RegisteredAtUtc),
                payable.SupplierName,
                payable.Category.ToDisplayName(),
                payable.Description,
                payable.Document,
                payable.InstallmentText,
                CsvValues.Date(payable.DueOn),
                payment.Method.ToDisplayName(),
                CsvValues.Money(payment.Amount),
                CsvValues.Bool(payment.CameFromCashRegister),
                payment.IsActive ? "Valendo" : "Estornado",
                Moment(payment.ReversedAtUtc),
                payment.ReversedBy,
                payment.ReversalReason,
                payment.Notes,
                payment.RegisteredBy);
        }

        return sheet;
    }

    /// <summary>Entradas de compra, com fornecedor, nota e custo, para conferir as notas e calcular o custo médio.</summary>
    private async Task<XlsxSheet> ExportPurchasesAsync(MovementFilter filter, bool showsCosts, CancellationToken cancellationToken)
    {
        List<string> headers = ["Data", "Fornecedor", "Nº da NF", "Código", "Produto", "Tamanho", "Cor", "Quantidade"];
        if (showsCosts)
        {
            headers.AddRange(["Custo unitário", "Custo total"]);
        }

        headers.AddRange(["Motivo", "Observações", "Registrado por"]);
        var sheet = new XlsxSheet(headers);
        var movements = (await stock.GetMovementsAsync(filter with { Kind = StockMovementKind.Purchase }, PageRequest.All, cancellationToken)).Items;
        foreach (var movement in movements.Reverse())
        {
            List<string> cells =
            [
                Moment(movement.OccurredAtUtc),
                movement.Supplier?.Name ?? string.Empty,
                movement.Document,
                movement.Product?.Code ?? string.Empty,
                movement.Product?.Name ?? string.Empty,
                movement.Product?.Size ?? string.Empty,
                movement.Product?.Color ?? string.Empty,
                CsvValues.Quantity(movement.Quantity),
            ];
            if (showsCosts)
            {
                cells.AddRange(
                [
                    CsvValues.Money(movement.UnitCost),
                    CsvValues.Money(movement.UnitCost is { } cost ? Money.Round(cost * movement.Quantity) : null),
                ]);
            }

            cells.AddRange([movement.Reason, movement.Notes, movement.RegisteredBy]);
            sheet.Add(cells);
        }

        return sheet;
    }
}
