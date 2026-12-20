using System.Globalization;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Reports;

/// <summary>
/// Números da tela inicial e relatórios. Vendas canceladas não contam como vendidas e devoluções reduzem o valor vendido, como na tela
/// de vendas. Custos e margens são estimativas pelo custo gravado em cada venda, sem valor contábil ou fiscal, e só aparecem para quem
/// pode vê-los.
/// </summary>
public interface IReportService
{
    /// <summary>Verdadeiro para os relatórios que pedem um período.</summary>
    static bool UsesPeriod(ReportKind kind) => kind is not (ReportKind.StockPosition or ReportKind.BelowMinimum);

    /// <summary>Verdadeiro para os relatórios de produtos, que podem ser limitados a uma categoria.</summary>
    static bool UsesCategory(ReportKind kind) => kind is ReportKind.SalesByProduct or ReportKind.BestSellers or ReportKind.LeastSold
        or ReportKind.StockPosition or ReportKind.BelowMinimum or ReportKind.IdleProducts;

    /// <summary>Contagens para todos; os valores de vendas, só para quem pode ver relatórios.</summary>
    Task<StoreDashboard> GetDashboardAsync(CancellationToken cancellationToken = default);

    Task<OperationResult<ReportTable>> BuildAsync(ReportRequest request, CancellationToken cancellationToken = default);

    /// <summary>Planilha do Excel com as mesmas linhas e a linha de totais. Exportar pede a permissão das planilhas.</summary>
    Task<OperationResult<XlsxFile>> ExportAsync(ReportTable table, CancellationToken cancellationToken = default);
}

/// <inheritdoc cref="IReportService"/>
public sealed class ReportService(
    ICatalogRepository catalog,
    ICategoryRepository categories,
    ICustomerRepository customers,
    IStockRepository stock,
    ISaleRepository sales,
    ISettingsService settings,
    AccessControl access,
    TimeProvider clock) : IReportService
{
    /// <summary>Quantos produtos aparecem na lista de mais vendidos da tela inicial.</summary>
    public const int TopSellerCount = 5;

    public const string EstimateNote = "Custos e margens são estimativas, pelo custo cadastrado no momento de cada venda, sem valor contábil ou fiscal.";

    private const string SalesNote = "Vendas canceladas não entram, e as devoluções já estão descontadas.";
    private const string MissingCostNote = "Produtos vendidos sem custo cadastrado ficam sem margem.";
    private const string NeverSold = "Nunca vendido";
    private const string CategoryHeader = "Categoria";

    private static readonly CultureInfo Brazil = CultureInfo.GetCultureInfo("pt-BR");

    private TimeZoneInfo Zone => clock.LocalTimeZone;

    private DateOnly Today => DateOnly.FromDateTime(clock.GetLocalNow().DateTime);

    public static string GetTitle(ReportKind kind) => kind switch
    {
        ReportKind.SalesByProduct => "Vendas por produto",
        ReportKind.SalesByCustomer => "Vendas por cliente",
        ReportKind.SalesByMethod => "Vendas por modalidade",
        ReportKind.BestSellers => "Mais vendidos",
        ReportKind.LeastSold => "Menos vendidos",
        ReportKind.Discounts => "Descontos",
        ReportKind.Receivables => "Recebidas e pendentes",
        ReportKind.StockPosition => "Posição de estoque",
        ReportKind.BelowMinimum => "Abaixo do mínimo",
        ReportKind.IdleProducts => "Produtos parados",
        ReportKind.Movements => "Movimentações",
        _ => "Vendas por dia",
    };

    public static string Describe(ReportKind kind) => kind switch
    {
        ReportKind.SalesByProduct => "Quanto cada produto vendeu, com a margem estimada.",
        ReportKind.SalesByCustomer => "Compras de cada cliente, com o que falta receber.",
        ReportKind.SalesByMethod => "Valores informados em cada modalidade de pagamento.",
        ReportKind.BestSellers => "Tamanhos e cores que mais saíram, em quantidade.",
        ReportKind.LeastSold => "Itens à venda que menos saíram, inclusive os que não venderam.",
        ReportKind.Discounts => "Vendas com promoção ou desconto, e quem autorizou.",
        ReportKind.Receivables => "O que já foi recebido e o que ainda falta, venda a venda.",
        ReportKind.StockPosition => "Saldo atual de cada item, com o valor a custo e a venda.",
        ReportKind.BelowMinimum => "Itens sem estoque ou no estoque mínimo, para repor.",
        ReportKind.IdleProducts => "Itens com saldo que não venderam no período.",
        ReportKind.Movements => "Entradas, saídas e ajustes de estoque, um a um.",
        _ => "Vendas, peças, descontos e recebimentos de cada dia.",
    };

    public async Task<StoreDashboard> GetDashboardAsync(CancellationToken cancellationToken = default)
    {
        await access.IsEnforcedAsync(cancellationToken);
        var families = (await catalog.SearchAsync(new CatalogFilter { IsActive = true }, PageRequest.All, cancellationToken)).Items;
        var available = families.SelectMany(family => family.Variations.Where(variation => variation.IsActive)).ToList();
        var levels = available.Select(variation => ProductFamily.GetStockLevel(variation.Stock, variation.MinimumStock)).ToList();
        var customerCount = await customers.CountAsync(cancellationToken);
        return new StoreDashboard(
            families.Count,
            available.Count,
            levels.Count(level => level == StockLevel.Low),
            levels.Count(level => level == StockLevel.Out),
            customerCount,
            access.Has(AccessRight.ViewReports) ? await GetSalesFiguresAsync(cancellationToken) : null);
    }

    public async Task<OperationResult<ReportTable>> BuildAsync(ReportRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await access.DemandAsync(AccessRight.ViewReports, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<ReportTable>(denied.Issues);
        }

        if (!settings.Current.Store.UsesCategories)
        {
            // Sem categorias à vista, um filtro guardado de antes não pode esconder produtos sem que a pessoa saiba.
            request = request with { CategoryId = null, WithoutCategory = false };
        }

        var showsCosts = access.Has(AccessRight.ViewCosts);
        var draft = request.Kind switch
        {
            ReportKind.SalesByProduct => await SalesByProductAsync(request, showsCosts, cancellationToken),
            ReportKind.SalesByCustomer => SalesByCustomer(await GetSalesAsync(request.Period, cancellationToken)),
            ReportKind.SalesByMethod => SalesByMethod(await GetSalesAsync(request.Period, cancellationToken)),
            ReportKind.BestSellers => await BestSellersAsync(request, cancellationToken),
            ReportKind.LeastSold => await LeastSoldAsync(request, cancellationToken),
            ReportKind.Discounts => Discounts(await GetSalesAsync(request.Period, cancellationToken)),
            ReportKind.Receivables => Receivables(await GetSalesAsync(request.Period, cancellationToken)),
            ReportKind.StockPosition => await StockPositionAsync(request, showsCosts, cancellationToken),
            ReportKind.BelowMinimum => await BelowMinimumAsync(request, cancellationToken),
            ReportKind.IdleProducts => await IdleProductsAsync(request, showsCosts, cancellationToken),
            ReportKind.Movements => await MovementsAsync(request.Period, cancellationToken),
            _ => SalesByDay(await GetSalesAsync(request.Period, cancellationToken), showsCosts),
        };
        if (!settings.Current.Store.UsesCategories)
        {
            draft = WithoutCategory(draft);
        }

        var scope = IReportService.UsesPeriod(request.Kind)
            ? DescribePeriod(request.Period)
            : $"Posição em {clock.GetLocalNow().DateTime.ToString("dd/MM/yyyy 'às' HH:mm", Brazil)}";
        if (IReportService.UsesCategory(request.Kind) && settings.Current.Store.UsesCategories
            && await DescribeCategoryAsync(request, cancellationToken) is { } category)
        {
            scope += $" · {category}";
        }

        return Operation.Success(new ReportTable(
            request.Kind,
            GetTitle(request.Kind),
            scope,
            draft.Columns,
            draft.Rows,
            draft.Totals,
            draft.Notes,
            clock.GetLocalNow().DateTime,
            access.ActingName));
    }

    public async Task<OperationResult<XlsxFile>> ExportAsync(ReportTable table, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (await access.DemandAsync(AccessRight.ExchangeData, cancellationToken) is { Succeeded: false } denied)
        {
            return Operation.Failure<XlsxFile>(denied.Issues);
        }

        var sheet = new XlsxSheet([.. table.Columns.Select(column => column.Kind == ReportColumnKind.Percent ? $"{column.Header} (%)" : column.Header)]);
        foreach (var row in table.Rows)
        {
            sheet.Add([.. table.Columns.Select((column, index) => ReportFormat.ForSheet(column, row.Cells[index]))]);
        }

        if (table.Totals is { } totals)
        {
            sheet.Add([.. table.Columns.Select((column, index) => ReportFormat.ForSheet(column, totals.Cells[index]))]);
        }

        var day = table.GeneratedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        sheet.Title = table.Title;
        return Operation.Success(sheet.ToFile($"{table.Title} {day}"));
    }

    /// <summary>"De 01/12/2026 a 15/12/2026", "Em 15/12/2026" ou "Todo o período".</summary>
    public static string DescribePeriod(DateRange period)
    {
        ArgumentNullException.ThrowIfNull(period);
        return period switch
        {
            { From: { } from, To: { } to } when from == to => $"Em {BrazilianFormat.Date(from)}",
            { From: { } from, To: { } to } => $"De {BrazilianFormat.Date(from)} a {BrazilianFormat.Date(to)}",
            { From: { } from } => $"Desde {BrazilianFormat.Date(from)}",
            { To: { } to } => $"Até {BrazilianFormat.Date(to)}",
            _ => "Todo o período",
        };
    }

    private async Task<string?> DescribeCategoryAsync(ReportRequest request, CancellationToken cancellationToken)
    {
        if (request.WithoutCategory)
        {
            return "Produtos sem categoria";
        }

        if (request.CategoryId is not { } id)
        {
            return null;
        }

        var category = (await categories.GetAllAsync(cancellationToken)).FirstOrDefault(candidate => candidate.Id == id);
        return category is null ? null : $"Categoria {category.FullName}";
    }

    private async Task<DashboardSales> GetSalesFiguresAsync(CancellationToken cancellationToken)
    {
        var today = Today;
        var month = (await GetSalesAsync(DateRange.MonthOf(today), cancellationToken)).ToList();
        var ofToday = month.Where(sale => LocalDay(sale.SoldAtUtc) == today).ToList();
        var pending = new List<Sale>();
        foreach (var status in new[] { PaymentStatus.Pending, PaymentStatus.PartiallyPaid })
        {
            pending.AddRange((await sales.SearchAsync(new SaleFilter { PaymentStatus = status }, PageRequest.All, cancellationToken)).Items);
        }

        pending.RemoveAll(sale => sale.Status == SaleStatus.Cancelled || sale.Outstanding <= 0);
        var topSellers = SoldItems(month)
            .GroupBy(sold => sold.Item.ProductId)
            .Select(group => new TopSeller(
                group.First().Item.Description, group.Sum(sold => sold.Quantity), group.First().Item.Unit, group.Sum(sold => sold.Total)))
            .Where(seller => seller.Quantity > 0)
            .OrderByDescending(seller => seller.Quantity)
            .ThenByDescending(seller => seller.Total)
            .ThenBy(seller => seller.Name, StringComparer.CurrentCulture)
            .Take(TopSellerCount)
            .ToList();
        return new DashboardSales(
            new SalesFigure(ofToday.Count, ofToday.Sum(sale => sale.NetTotal)),
            new SalesFigure(month.Count, month.Sum(sale => sale.NetTotal)),
            month.Sum(sale => sale.ItemDiscount + sale.SaleDiscount),
            pending.Sum(sale => sale.Outstanding),
            pending.Count,
            topSellers);
    }

    /// <summary>Vendas do período, sem as canceladas, da mais antiga para a mais recente.</summary>
    private async Task<IReadOnlyList<Sale>> GetSalesAsync(DateRange period, CancellationToken cancellationToken) =>
    [
        .. (await sales.SearchAsync(new SaleFilter { Period = period }, PageRequest.All, cancellationToken)).Items
            .Where(sale => sale.Status != SaleStatus.Cancelled)
            .OrderBy(sale => sale.SoldAtUtc)
            .ThenBy(sale => sale.Number),
    ];

    /// <summary>Itens vendidos, já sem o que foi devolvido.</summary>
    private static IEnumerable<SoldItem> SoldItems(IEnumerable<Sale> list) =>
        list.SelectMany(sale => sale.Items.Select(item => new SoldItem(sale, item)));

    /// <summary>Produtos dentro do filtro de categoria, com as variações. Sem filtro, todos, inclusive os desativados.</summary>
    private async Task<IReadOnlyList<ProductFamily>> GetFamiliesAsync(ReportRequest request, CancellationToken cancellationToken) =>
        (await catalog.SearchAsync(
            new CatalogFilter { CategoryId = request.CategoryId, WithoutCategory = request.WithoutCategory }, PageRequest.All, cancellationToken)).Items;

    private DateOnly LocalDay(DateTime utc) => DateOnly.FromDateTime(LocalTime(utc));

    private DateTime LocalTime(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    private static decimal? Margin(decimal total, decimal? cost) => cost is { } known ? total - known : null;

    private static decimal? MarginPercent(decimal total, decimal? cost) =>
        cost is { } known && total > 0 ? Math.Round((total - known) / total * 100, 1, MidpointRounding.AwayFromZero) : null;

    /// <summary>Soma os custos; nula quando algum item não tem custo, para não mostrar uma margem maior do que a real.</summary>
    private static decimal? SumCosts(IEnumerable<SoldItem> items)
    {
        decimal sum = 0;
        foreach (var item in items)
        {
            if (item.Cost is not { } cost)
            {
                return null;
            }

            sum += cost;
        }

        return sum;
    }

    private static List<string> CostNotes(bool showsCosts, bool hasMissingCost)
    {
        List<string> notes = [SalesNote];
        if (showsCosts)
        {
            notes.Add(EstimateNote);
            if (hasMissingCost)
            {
                notes.Add(MissingCostNote);
            }
        }

        return notes;
    }

    private Draft SalesByDay(IReadOnlyList<Sale> list, bool showsCosts)
    {
        List<ReportColumn> columns =
        [
            new("Dia", ReportColumnKind.Date),
            new("Vendas", ReportColumnKind.Count),
            new("Peças", ReportColumnKind.Quantity),
            new("Descontos", ReportColumnKind.Money),
            new("Devoluções", ReportColumnKind.Money),
            new("Total vendido", ReportColumnKind.Money),
            new("Recebido", ReportColumnKind.Money),
            new("A receber", ReportColumnKind.Money),
        ];
        if (showsCosts)
        {
            columns.AddRange([new("Custo estimado", ReportColumnKind.Money), new("Margem estimada", ReportColumnKind.Money)]);
        }

        var rows = new List<ReportRow>();
        var hasMissingCost = false;
        foreach (var day in list.GroupBy(sale => LocalDay(sale.SoldAtUtc)).OrderBy(group => group.Key))
        {
            var items = SoldItems(day).ToList();
            var cost = SumCosts(items);
            hasMissingCost |= cost is null;
            List<object?> cells =
            [
                day.Key,
                day.Count(),
                items.Sum(item => item.Quantity),
                day.Sum(sale => sale.ItemDiscount + sale.SaleDiscount),
                day.Sum(sale => sale.ReturnedTotal),
                day.Sum(sale => sale.NetTotal),
                day.Sum(sale => sale.NetReceived),
                day.Sum(sale => sale.Outstanding),
            ];
            if (showsCosts)
            {
                cells.AddRange([cost, Margin(day.Sum(sale => sale.NetTotal), cost)]);
            }

            rows.Add(new ReportRow(cells));
        }

        var all = SoldItems(list).ToList();
        var totalCost = SumCosts(all);
        List<object?> totals =
        [
            "Total",
            list.Count,
            all.Sum(item => item.Quantity),
            list.Sum(sale => sale.ItemDiscount + sale.SaleDiscount),
            list.Sum(sale => sale.ReturnedTotal),
            list.Sum(sale => sale.NetTotal),
            list.Sum(sale => sale.NetReceived),
            list.Sum(sale => sale.Outstanding),
        ];
        if (showsCosts)
        {
            totals.AddRange([totalCost, Margin(list.Sum(sale => sale.NetTotal), totalCost)]);
        }

        var notes = CostNotes(showsCosts, hasMissingCost);
        notes.Add("Descontos são os dados pelo operador, sem as promoções. Devoluções e recebimentos contam no dia da venda.");
        return new Draft(columns, rows, rows.Count > 0 ? new ReportRow(totals) : null, notes);
    }

    private async Task<Draft> SalesByProductAsync(ReportRequest request, bool showsCosts, CancellationToken cancellationToken)
    {
        var families = await GetFamiliesAsync(request, cancellationToken);
        var familyOf = families.SelectMany(family => family.Variations.Select(variation => (variation.Id, family))).ToDictionary();
        List<ReportColumn> columns =
        [
            new("Código"),
            new("Produto"),
            new(CategoryHeader),
            new("Peças vendidas", ReportColumnKind.Quantity),
            new("Devolvidas", ReportColumnKind.Quantity),
            new("Total vendido", ReportColumnKind.Money),
        ];
        if (showsCosts)
        {
            columns.AddRange(
            [
                new("Custo estimado", ReportColumnKind.Money),
                new("Margem estimada", ReportColumnKind.Money),
                new("Margem", ReportColumnKind.Percent),
            ]);
        }

        var sold = SoldItems(await GetSalesAsync(request.Period, cancellationToken))
            .Where(item => familyOf.ContainsKey(item.Item.ProductId))
            .GroupBy(item => familyOf[item.Item.ProductId].Id)
            .Select(group => (Family: familyOf[group.First().Item.ProductId], Items: group.ToList()))
            .Select(entry => (entry.Family, entry.Items, Total: entry.Items.Sum(item => item.Total), Cost: SumCosts(entry.Items)))
            .OrderByDescending(entry => entry.Total)
            .ThenBy(entry => entry.Family.Name, StringComparer.CurrentCulture)
            .ToList();
        var rows = sold.Select(entry =>
        {
            List<object?> cells =
            [
                entry.Family.Code,
                entry.Family.Name,
                entry.Family.Category?.FullName ?? string.Empty,
                entry.Items.Sum(item => item.Quantity),
                entry.Items.Sum(item => item.Item.ReturnedQuantity),
                entry.Total,
            ];
            if (showsCosts)
            {
                cells.AddRange([entry.Cost, Margin(entry.Total, entry.Cost), MarginPercent(entry.Total, entry.Cost)]);
            }

            return new ReportRow(cells);
        }).ToList();

        var all = sold.SelectMany(entry => entry.Items).ToList();
        var total = all.Sum(item => item.Total);
        var totalCost = SumCosts(all);
        List<object?> totals = ["Total", null, null, all.Sum(item => item.Quantity), all.Sum(item => item.Item.ReturnedQuantity), total];
        if (showsCosts)
        {
            totals.AddRange([totalCost, Margin(total, totalCost), MarginPercent(total, totalCost)]);
        }

        return new Draft(columns, rows, rows.Count > 0 ? new ReportRow(totals) : null, CostNotes(showsCosts, sold.Exists(entry => entry.Cost is null)));
    }

    private Draft SalesByCustomer(IReadOnlyList<Sale> list)
    {
        List<ReportColumn> columns =
        [
            new("Cliente"),
            new("Vendas", ReportColumnKind.Count),
            new("Peças", ReportColumnKind.Quantity),
            new("Total vendido", ReportColumnKind.Money),
            new("Recebido", ReportColumnKind.Money),
            new("A receber", ReportColumnKind.Money),
            new("Última compra", ReportColumnKind.Date),
        ];
        var rows = list
            .GroupBy(sale => sale.CustomerId ?? 0)
            .Select(group => (Name: group.Last().CustomerName, Sales: group.ToList()))
            .OrderByDescending(entry => entry.Sales.Sum(sale => sale.NetTotal))
            .ThenBy(entry => entry.Name, StringComparer.CurrentCulture)
            .Select(entry => new ReportRow(
            [
                entry.Name,
                entry.Sales.Count,
                SoldItems(entry.Sales).Sum(item => item.Quantity),
                entry.Sales.Sum(sale => sale.NetTotal),
                entry.Sales.Sum(sale => sale.NetReceived),
                entry.Sales.Sum(sale => sale.Outstanding),
                LocalDay(entry.Sales.Max(sale => sale.SoldAtUtc)),
            ]))
            .ToList();
        ReportRow totals = new(
        [
            "Total",
            list.Count,
            SoldItems(list).Sum(item => item.Quantity),
            list.Sum(sale => sale.NetTotal),
            list.Sum(sale => sale.NetReceived),
            list.Sum(sale => sale.Outstanding),
            null,
        ]);
        return new Draft(
            columns,
            rows,
            rows.Count > 0 ? totals : null,
            [SalesNote, $"As vendas sem cliente identificado aparecem juntas, como \"{Sale.UnidentifiedCustomer}\"."]);
    }

    private static Draft SalesByMethod(IReadOnlyList<Sale> list)
    {
        List<ReportColumn> columns =
        [
            new("Modalidade"),
            new("Pagamentos", ReportColumnKind.Count),
            new("Valor", ReportColumnKind.Money),
            new("Recebido", ReportColumnKind.Money),
            new("A receber", ReportColumnKind.Money),
        ];
        var payments = list.SelectMany(sale => sale.Payments).ToList();
        var rows = payments
            .GroupBy(payment => payment.Method)
            .OrderBy(group => group.Key)
            .Select(group => new ReportRow(
            [
                group.Key.ToDisplayName(),
                group.Count(),
                group.Sum(payment => payment.Amount),
                group.Sum(payment => payment.ReceivedAmount),
                group.Sum(payment => payment.Outstanding),
            ]))
            .ToList();
        ReportRow totals = new(
        [
            "Total",
            payments.Count,
            payments.Sum(payment => payment.Amount),
            payments.Sum(payment => payment.ReceivedAmount),
            payments.Sum(payment => payment.Outstanding),
        ]);
        List<string> notes =
        [
            "Vendas canceladas não entram. Os valores são os informados pelo operador: nada é conferido com bancos ou maquininhas.",
        ];
        if (list.Sum(sale => sale.RefundedTotal) is > 0 and var refunded)
        {
            notes.Add($"Em devoluções, {BrazilianFormat.Money(refunded)} voltaram para os clientes; esse valor não é separado por modalidade.");
        }

        return new Draft(columns, rows, rows.Count > 0 ? totals : null, notes);
    }

    private async Task<Draft> BestSellersAsync(ReportRequest request, CancellationToken cancellationToken)
    {
        var families = await GetFamiliesAsync(request, cancellationToken);
        var variations = families.SelectMany(family => family.Variations).Select(variation => variation.Id).ToHashSet();
        List<ReportColumn> columns =
        [
            new("Posição", ReportColumnKind.Count),
            new("Código"),
            new("Produto"),
            new("Tamanho"),
            new("Cor"),
            new("Quantidade", ReportColumnKind.Quantity),
            new("Total vendido", ReportColumnKind.Money),
        ];
        var ranked = SoldItems(await GetSalesAsync(request.Period, cancellationToken))
            .Where(item => variations.Contains(item.Item.ProductId))
            .GroupBy(item => item.Item.ProductId)
            .Select(group => (Item: group.Last().Item, Quantity: group.Sum(item => item.Quantity), Total: group.Sum(item => item.Total)))
            .Where(entry => entry.Quantity > 0)
            .OrderByDescending(entry => entry.Quantity)
            .ThenByDescending(entry => entry.Total)
            .ThenBy(entry => entry.Item.ProductName, StringComparer.CurrentCulture)
            .ToList();
        var rows = ranked.Select((entry, index) => new ReportRow(
            [index + 1, entry.Item.ProductCode, entry.Item.ProductName, entry.Item.Size, entry.Item.Color, entry.Quantity, entry.Total])).ToList();
        ReportRow totals = new(["Total", null, null, null, null, ranked.Sum(entry => entry.Quantity), ranked.Sum(entry => entry.Total)]);
        return new Draft(columns, rows, rows.Count > 0 ? totals : null, [SalesNote]);
    }

    private async Task<Draft> LeastSoldAsync(ReportRequest request, CancellationToken cancellationToken)
    {
        var families = await GetFamiliesAsync(request, cancellationToken);
        var sold = SoldItems(await GetSalesAsync(request.Period, cancellationToken))
            .GroupBy(item => item.Item.ProductId)
            .ToDictionary(group => group.Key, group => (Quantity: group.Sum(item => item.Quantity), Total: group.Sum(item => item.Total)));
        List<ReportColumn> columns =
        [
            new("Código"),
            new("Produto"),
            new("Tamanho"),
            new("Cor"),
            new(CategoryHeader),
            new("Quantidade", ReportColumnKind.Quantity),
            new("Total vendido", ReportColumnKind.Money),
            new("Saldo", ReportColumnKind.Quantity),
        ];
        var rows = Available(families)
            .Select(entry => (entry.Family, entry.Variation, Sold: sold.GetValueOrDefault(entry.Variation.Id)))
            .OrderBy(entry => entry.Sold.Quantity)
            .ThenBy(entry => entry.Sold.Total)
            .ThenBy(entry => entry.Variation.FullName, StringComparer.CurrentCulture)
            .Select(entry => new ReportRow(
            [
                entry.Variation.Code,
                entry.Family.Name,
                entry.Variation.Size,
                entry.Variation.Color,
                entry.Family.Category?.FullName ?? string.Empty,
                entry.Sold.Quantity,
                entry.Sold.Total,
                entry.Variation.Stock,
            ]))
            .ToList();
        return new Draft(columns, rows, null, [SalesNote, "Lista os itens ativos, dos que menos venderam para os que mais venderam; os primeiros não venderam nada."]);
    }

    private Draft Discounts(IReadOnlyList<Sale> list)
    {
        List<ReportColumn> columns =
        [
            new("Venda"),
            new("Data", ReportColumnKind.Moment),
            new("Cliente"),
            new("Subtotal", ReportColumnKind.Money),
            new("Promoção", ReportColumnKind.Money),
            new("Nos itens", ReportColumnKind.Money),
            new("Na venda", ReportColumnKind.Money),
            new("Descontos", ReportColumnKind.Money),
            new("Do subtotal", ReportColumnKind.Percent),
            new("Autorizado por"),
            new("Registrada por"),
        ];
        var discounted = list.Where(sale => sale.TotalDiscount > 0).ToList();
        var rows = discounted.Select(sale => new ReportRow(
        [
            sale.NumberText,
            LocalTime(sale.SoldAtUtc),
            sale.CustomerName,
            sale.Subtotal,
            sale.PromotionDiscount,
            sale.ItemDiscount,
            sale.SaleDiscount,
            sale.TotalDiscount,
            Share(sale.TotalDiscount, sale.Subtotal),
            sale.DiscountAuthorizedBy,
            sale.RegisteredBy,
        ])).ToList();

        var subtotal = discounted.Sum(sale => sale.Subtotal);
        var discount = discounted.Sum(sale => sale.TotalDiscount);
        ReportRow totals = new(
        [
            "Total",
            null,
            null,
            subtotal,
            discounted.Sum(sale => sale.PromotionDiscount),
            discounted.Sum(sale => sale.ItemDiscount),
            discounted.Sum(sale => sale.SaleDiscount),
            discount,
            Share(discount, subtotal),
            null,
            null,
        ]);
        return new Draft(
            columns,
            rows,
            rows.Count > 0 ? totals : null,
            [
                "Vendas canceladas não entram.",
                "Promoção é a diferença para o preço promocional e não conta como desconto do operador. \"Autorizado por\" aparece quando o desconto passou do limite.",
            ]);
    }

    private static decimal? Share(decimal part, decimal whole) =>
        whole > 0 ? Math.Round(part / whole * 100, 1, MidpointRounding.AwayFromZero) : null;

    private Draft Receivables(IReadOnlyList<Sale> list)
    {
        List<ReportColumn> columns =
        [
            new("Venda"),
            new("Data", ReportColumnKind.Moment),
            new("Cliente"),
            new("Total", ReportColumnKind.Money),
            new("Recebido", ReportColumnKind.Money),
            new("A receber", ReportColumnKind.Money),
            new("Situação"),
            new("Modalidades"),
        ];
        var rows = list.Select(sale => new ReportRow(
        [
            sale.NumberText,
            LocalTime(sale.SoldAtUtc),
            sale.CustomerName,
            sale.NetTotal,
            sale.NetReceived,
            sale.Outstanding,
            sale.PaymentStatus.ToDisplayName(),
            string.Join(", ", sale.Payments.Select(payment => payment.Method.ToDisplayName()).Distinct()),
        ])).ToList();
        ReportRow totals = new(
            ["Total", null, null, list.Sum(sale => sale.NetTotal), list.Sum(sale => sale.NetReceived), list.Sum(sale => sale.Outstanding), null, null]);
        var pending = list.Count(sale => sale.Outstanding > 0);
        return new Draft(
            columns,
            rows,
            rows.Count > 0 ? totals : null,
            [
                SalesNote,
                pending == 0 ? "Nenhuma venda do período tem valor a receber."
                    : pending == 1 ? "1 venda do período tem valor a receber."
                    : $"{pending} vendas do período têm valor a receber.",
                "Recebido é o que o operador informou: nada é conferido com bancos ou maquininhas.",
            ]);
    }

    private async Task<Draft> StockPositionAsync(ReportRequest request, bool showsCosts, CancellationToken cancellationToken)
    {
        var families = await GetFamiliesAsync(request, cancellationToken);
        List<ReportColumn> columns =
        [
            new("Código"),
            new("Produto"),
            new("Tamanho"),
            new("Cor"),
            new(CategoryHeader),
            new("Saldo", ReportColumnKind.Quantity),
        ];
        if (showsCosts)
        {
            columns.AddRange([new("Custo", ReportColumnKind.Money), new("Valor a custo", ReportColumnKind.Money)]);
        }

        columns.AddRange([new("Preço", ReportColumnKind.Money), new("Valor a venda", ReportColumnKind.Money)]);

        // Itens desativados com saldo ainda são mercadoria na loja.
        var items = families
            .SelectMany(family => family.Variations.Select(variation => (Family: family, Variation: variation)))
            .Where(entry => (entry.Family.IsActive && entry.Variation.IsActive) || entry.Variation.Stock != 0)
            .OrderBy(entry => entry.Family.Name, StringComparer.CurrentCulture)
            .ThenBy(entry => entry.Variation.Id)
            .ToList();
        var rows = new List<ReportRow>();
        decimal? costValue = 0;
        decimal saleValue = 0;
        foreach (var (family, variation) in items)
        {
            var counted = Math.Max(0, variation.Stock);
            var cost = variation.Cost is { } unitCost ? Money.Round(counted * unitCost) : (decimal?)null;
            var sale = variation.Price is { } price ? Money.Round(counted * price) : 0;
            costValue = counted == 0 ? costValue : costValue + cost;
            saleValue += sale;
            List<object?> cells =
            [
                variation.Code,
                family.Name,
                variation.Size,
                variation.Color,
                family.Category?.FullName ?? string.Empty,
                variation.Stock,
            ];
            if (showsCosts)
            {
                cells.AddRange([variation.Cost, cost]);
            }

            cells.AddRange([variation.Price, sale]);
            rows.Add(new ReportRow(cells));
        }

        List<object?> totals = ["Total", null, null, null, null, items.Sum(entry => Math.Max(0, entry.Variation.Stock))];
        if (showsCosts)
        {
            totals.AddRange([null, costValue]);
        }

        totals.AddRange([null, saleValue]);
        List<string> notes =
        [
            "Valores pelo custo e pelo preço de venda atuais do cadastro. Saldos negativos são pendências de contagem e não entram nos valores.",
        ];
        if (showsCosts)
        {
            notes.Add(costValue is null
                ? "Há itens com saldo e sem custo cadastrado: o valor a custo total fica em branco."
                : EstimateNote.Replace(", pelo custo cadastrado no momento de cada venda", string.Empty, StringComparison.Ordinal));
        }

        return new Draft(columns, rows, rows.Count > 0 ? new ReportRow(totals) : null, notes);
    }

    private async Task<Draft> BelowMinimumAsync(ReportRequest request, CancellationToken cancellationToken)
    {
        var families = await GetFamiliesAsync(request, cancellationToken);
        List<ReportColumn> columns =
        [
            new("Código"),
            new("Produto"),
            new("Tamanho"),
            new("Cor"),
            new(CategoryHeader),
            new("Saldo", ReportColumnKind.Quantity),
            new("Mínimo", ReportColumnKind.Quantity),
            new("Falta para o mínimo", ReportColumnKind.Quantity),
            new("Situação"),
        ];
        var rows = Available(families)
            .Select(entry => (entry.Family, entry.Variation, Level: ProductFamily.GetStockLevel(entry.Variation.Stock, entry.Variation.MinimumStock)))
            .Where(entry => entry.Level != StockLevel.Normal)
            .OrderByDescending(entry => entry.Level)
            .ThenBy(entry => entry.Variation.FullName, StringComparer.CurrentCulture)
            .Select(entry => new ReportRow(
            [
                entry.Variation.Code,
                entry.Family.Name,
                entry.Variation.Size,
                entry.Variation.Color,
                entry.Family.Category?.FullName ?? string.Empty,
                entry.Variation.Stock,
                entry.Variation.MinimumStock,
                Math.Max(0, entry.Variation.MinimumStock - entry.Variation.Stock),
                entry.Level.ToDisplayName(),
            ]))
            .ToList();
        return new Draft(
            columns,
            rows,
            null,
            ["Itens ativos sem estoque ou com o saldo no estoque mínimo, ou abaixo dele. O mínimo é o do cadastro do produto ou da variação."]);
    }

    private async Task<Draft> IdleProductsAsync(ReportRequest request, bool showsCosts, CancellationToken cancellationToken)
    {
        var families = await GetFamiliesAsync(request, cancellationToken);
        var soldInPeriod = SoldItems(await GetSalesAsync(request.Period, cancellationToken))
            .Where(item => item.Quantity > 0)
            .Select(item => item.Item.ProductId)
            .ToHashSet();
        var lastSold = await sales.GetLastSoldAsync(cancellationToken);
        List<ReportColumn> columns =
        [
            new("Código"),
            new("Produto"),
            new("Tamanho"),
            new("Cor"),
            new(CategoryHeader),
            new("Saldo", ReportColumnKind.Quantity),
            new("Última venda"),
        ];
        if (showsCosts)
        {
            columns.Add(new("Valor a custo", ReportColumnKind.Money));
        }

        columns.Add(new("Valor a venda", ReportColumnKind.Money));
        var idle = Available(families)
            .Where(entry => entry.Variation.Stock > 0 && !soldInPeriod.Contains(entry.Variation.Id))
            .Select(entry => (entry.Family, entry.Variation, Last: lastSold.TryGetValue(entry.Variation.Id, out var last) ? last : (DateTime?)null))
            .OrderBy(entry => entry.Last ?? DateTime.MinValue)
            .ThenBy(entry => entry.Variation.FullName, StringComparer.CurrentCulture)
            .ToList();
        var rows = idle.Select(entry =>
        {
            List<object?> cells =
            [
                entry.Variation.Code,
                entry.Family.Name,
                entry.Variation.Size,
                entry.Variation.Color,
                entry.Family.Category?.FullName ?? string.Empty,
                entry.Variation.Stock,
                entry.Last is { } last ? BrazilianFormat.Date(LocalDay(last)) : NeverSold,
            ];
            if (showsCosts)
            {
                cells.Add(entry.Variation.Cost is { } cost ? Money.Round(entry.Variation.Stock * cost) : null);
            }

            cells.Add(entry.Variation.Price is { } price ? Money.Round(entry.Variation.Stock * price) : null);
            return new ReportRow(cells);
        }).ToList();
        List<object?> totals = ["Total", null, null, null, null, idle.Sum(entry => entry.Variation.Stock), null];
        if (showsCosts)
        {
            totals.Add(idle.All(entry => entry.Variation.Cost is not null)
                ? idle.Sum(entry => Money.Round(entry.Variation.Stock * entry.Variation.Cost!.Value))
                : null);
        }

        totals.Add(idle.Sum(entry => entry.Variation.Price is { } price ? Money.Round(entry.Variation.Stock * price) : 0));
        return new Draft(
            columns,
            rows,
            rows.Count > 0 ? new ReportRow(totals) : null,
            ["Itens ativos com saldo que não tiveram nenhuma venda no período, dos parados há mais tempo para os mais recentes."]);
    }

    private async Task<Draft> MovementsAsync(DateRange period, CancellationToken cancellationToken)
    {
        List<ReportColumn> columns =
        [
            new("Data", ReportColumnKind.Moment),
            new("Código"),
            new("Produto"),
            new("Tipo"),
            new("Quantidade", ReportColumnKind.SignedQuantity),
            new("Saldo depois", ReportColumnKind.Quantity),
            new("Motivo"),
            new("Registrado por"),
        ];
        var movements = (await stock.GetMovementsAsync(new MovementFilter { Period = period }, PageRequest.All, cancellationToken)).Items.Reverse().ToList();
        var rows = movements.Select(movement => new ReportRow(
        [
            LocalTime(movement.OccurredAtUtc),
            movement.Product?.Code ?? string.Empty,
            movement.Product?.FullName ?? string.Empty,
            movement.Kind.ToDisplayName(),
            movement.Quantity,
            movement.Balance,
            movement.Sale is { } sale ? $"Venda {sale.NumberText}" : movement.Reason,
            movement.RegisteredBy,
        ])).ToList();
        var entries = movements.Where(movement => movement.Quantity > 0).Sum(movement => movement.Quantity);
        var exits = -movements.Where(movement => movement.Quantity < 0).Sum(movement => movement.Quantity);
        return new Draft(
            columns,
            rows,
            null,
            [$"Entradas: {BrazilianFormat.Quantity(entries)}. Saídas: {BrazilianFormat.Quantity(exits)}. Nenhuma movimentação é apagada."]);
    }

    /// <summary>Variações à venda, com o produto, por nome.</summary>
    private static IEnumerable<(ProductFamily Family, Product Variation)> Available(IEnumerable<ProductFamily> families) => families
        .Where(family => family.IsActive)
        .SelectMany(family => family.Variations.Where(variation => variation.IsActive).Select(variation => (family, variation)))
        .OrderBy(entry => entry.family.Name, StringComparer.CurrentCulture)
        .ThenBy(entry => entry.variation.Id);

    /// <summary>Item vendido, já sem o que voltou.</summary>
    private sealed record SoldItem(Sale Sale, SaleItem Item)
    {
        public decimal Quantity => Item.Quantity - Item.ReturnedQuantity;

        public decimal Total => Item.Total - Item.ReturnedAmount;

        /// <summary>Custo do que ficou com o cliente; nulo quando o produto não tinha custo.</summary>
        public decimal? Cost => Item.UnitCost is { } cost ? Money.Round(cost * Quantity) : null;
    }

    /// <summary>A loja não usa categorias: a coluna delas sairia vazia e só ocuparia espaço.</summary>
    private static Draft WithoutCategory(Draft draft)
    {
        var index = draft.Columns.ToList().FindIndex(column => column.Header == CategoryHeader);
        if (index < 0)
        {
            return draft;
        }

        static ReportRow Remove(ReportRow row, int index) => new([.. row.Cells.Where((_, position) => position != index)]);
        return draft with
        {
            Columns = [.. draft.Columns.Where((_, position) => position != index)],
            Rows = [.. draft.Rows.Select(row => Remove(row, index))],
            Totals = draft.Totals is { } totals ? Remove(totals, index) : null,
        };
    }

    private sealed record Draft(IReadOnlyList<ReportColumn> Columns, IReadOnlyList<ReportRow> Rows, ReportRow? Totals, IReadOnlyList<string> Notes);
}
