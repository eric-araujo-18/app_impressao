using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;
using ProductColumns = LabelStudio.Application.Exchange.ImportFields.Product;

namespace LabelStudio.Application.Exchange;

/// <summary>
/// Exportação em CSV para abrir direto no Excel. Produtos, categorias e clientes saem com os mesmos cabeçalhos da importação, para voltar a ser
/// importados; custos só saem para quem pode vê-los.
/// </summary>
public interface IExportService
{
    /// <summary>Verdadeiro para as exportações que pedem um período.</summary>
    static bool UsesPeriod(ExportKind kind) => kind >= ExportKind.Movements;

    /// <param name="kind">O que exportar.</param>
    /// <param name="period">Dias incluídos, nas exportações que pedem período.</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    Task<OperationResult<CsvFile>> ExportAsync(ExportKind kind, DateRange period, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IExportService"/>
public sealed class ExportService(
    ICatalogRepository catalog,
    ICategoryRepository categories,
    ICustomerRepository customers,
    IStockRepository stock,
    ISaleRepository sales,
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
        _ => "Produtos",
    };

    public async Task<OperationResult<CsvFile>> ExportAsync(ExportKind kind, DateRange period, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(period);
        if (await access.DemandAsync(AccessRight.ExchangeData, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<CsvFile>(denied.Issues);
        }

        var showsCosts = access.Has(AccessRight.ViewCosts);
        var sheet = kind switch
        {
            ExportKind.Categories => await ExportCategoriesAsync(cancellationToken),
            ExportKind.Customers => await ExportCustomersAsync(cancellationToken),
            ExportKind.Stock => await ExportStockAsync(showsCosts, cancellationToken),
            ExportKind.Movements => await ExportMovementsAsync(period, cancellationToken),
            ExportKind.Sales => ExportSales(await GetSalesAsync(period, cancellationToken)),
            ExportKind.SaleItems => ExportItems(await GetSalesAsync(period, cancellationToken), showsCosts),
            ExportKind.Payments => ExportPayments(await GetSalesAsync(period, cancellationToken)),
            _ => await ExportProductsAsync(showsCosts, cancellationToken),
        };
        return Operation.Success(sheet.ToFile(GetFileName(kind, period)));
    }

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

    private async Task<CsvSheet> ExportProductsAsync(bool showsCosts, CancellationToken cancellationToken)
    {
        var fields = ProductColumns.All.Where(field => showsCosts || !field.IsCost).ToList();
        var sheet = new CsvSheet([.. fields.Select(field => field.Name)]);
        var families = (await catalog.SearchAsync(new CatalogFilter(), PageRequest.All, cancellationToken)).Items;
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

    private async Task<CsvSheet> ExportCategoriesAsync(CancellationToken cancellationToken)
    {
        var sheet = new CsvSheet([.. ImportFields.Category.All.Select(field => field.Name)]);
        foreach (var category in await categories.GetAllAsync(cancellationToken))
        {
            sheet.Add(category.Name, category.Parent?.Name ?? string.Empty, CsvValues.Bool(category.IsActive));
        }

        return sheet;
    }

    private async Task<CsvSheet> ExportCustomersAsync(CancellationToken cancellationToken)
    {
        var sheet = new CsvSheet([.. ImportFields.Customer.All.Select(field => field.Name)]);
        foreach (var customer in (await customers.SearchAsync(null, PageRequest.All, cancellationToken)).Items)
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
    private async Task<CsvSheet> ExportStockAsync(bool showsCosts, CancellationToken cancellationToken)
    {
        List<string> headers = ["Código", "Produto", "Tamanho", "Cor", "Categoria", "Unidade", "Saldo", "Estoque mínimo", "Situação"];
        if (showsCosts)
        {
            headers.AddRange(["Custo", "Valor a custo"]);
        }

        headers.AddRange(["Preço de venda", "Valor a venda", "Ativo"]);
        var sheet = new CsvSheet(headers);
        foreach (var family in (await catalog.SearchAsync(new CatalogFilter(), PageRequest.All, cancellationToken)).Items)
        {
            foreach (var variation in family.Variations)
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
        }

        return sheet;
    }

    private async Task<CsvSheet> ExportMovementsAsync(DateRange period, CancellationToken cancellationToken)
    {
        var sheet = new CsvSheet(
            ["Data", "Código", "Produto", "Tamanho", "Cor", "Tipo", "Origem", "Quantidade", "Saldo depois", "Motivo", "Nº da NF", "Venda", "Observações",
             "Registrado por"]);
        var movements = (await stock.GetMovementsAsync(new MovementFilter { Period = period }, PageRequest.All, cancellationToken)).Items;
        foreach (var movement in movements.Reverse())
        {
            sheet.Add(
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
                movement.RegisteredBy);
        }

        return sheet;
    }

    /// <summary>Vendas do período, da mais antiga para a mais recente, com itens e pagamentos.</summary>
    private async Task<IEnumerable<Sale>> GetSalesAsync(DateRange period, CancellationToken cancellationToken) =>
        (await sales.SearchAsync(new SaleFilter { Period = period }, PageRequest.All, cancellationToken)).Items.Reverse();

    private CsvSheet ExportSales(IEnumerable<Sale> list)
    {
        var sheet = new CsvSheet(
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

    private CsvSheet ExportItems(IEnumerable<Sale> list, bool showsCosts)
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
        var sheet = new CsvSheet(headers);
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
    private CsvSheet ExportPayments(IEnumerable<Sale> list)
    {
        var sheet = new CsvSheet(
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
                    payment.Installments?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty,
                    CsvValues.Money(payment.InstallmentAmount),
                    CsvValues.Date(payment.DueDate),
                    payment.Reference,
                    payment.Notes);
            }
        }

        return sheet;
    }
}
