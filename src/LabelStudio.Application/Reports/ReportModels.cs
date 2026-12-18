using LabelStudio.Domain.Enums;

namespace LabelStudio.Application.Reports;

/// <summary>Relatórios do StockManager, na ordem em que aparecem na tela.</summary>
public enum ReportKind
{
    SalesByDay,
    SalesByProduct,
    SalesByCustomer,
    SalesByMethod,
    BestSellers,
    LeastSold,
    Discounts,
    Receivables,
    StockPosition,
    BelowMinimum,
    IdleProducts,
    Movements,
}

/// <summary>Como os valores de uma coluna são apresentados e exportados.</summary>
public enum ReportColumnKind
{
    Text,

    /// <summary>Contagem, como o número de vendas.</summary>
    Count,

    Quantity,

    /// <summary>Quantidade com sinal: entradas positivas, saídas negativas.</summary>
    SignedQuantity,

    Money,

    Percent,

    Date,

    /// <summary>Data e hora, já no horário local.</summary>
    Moment,
}

/// <param name="Header">Título da coluna.</param>
/// <param name="Kind">Tipo dos valores.</param>
public sealed record ReportColumn(string Header, ReportColumnKind Kind = ReportColumnKind.Text)
{
    /// <summary>Números ficam à direita, para que as casas se alinhem.</summary>
    public bool IsNumber => Kind is not (ReportColumnKind.Text or ReportColumnKind.Date or ReportColumnKind.Moment);
}

/// <summary>Uma linha: os valores, na ordem das colunas. Nulo é uma célula vazia.</summary>
public sealed record ReportRow(IReadOnlyList<object?> Cells);

/// <summary>Relatório pronto para mostrar, imprimir ou exportar.</summary>
/// <param name="Kind">Qual relatório.</param>
/// <param name="Title">Título, como "Vendas por dia".</param>
/// <param name="Scope">O que foi considerado: o período, a categoria ou o momento da posição.</param>
/// <param name="Columns">Colunas; as de custo só para quem pode vê-los.</param>
/// <param name="Rows">Linhas.</param>
/// <param name="Totals">Linha de totais; nula quando somar não faz sentido.</param>
/// <param name="Notes">Observações que acompanham o relatório, como a de que margens são estimativas.</param>
/// <param name="GeneratedAt">Momento, no horário local.</param>
/// <param name="GeneratedBy">Quem gerou.</param>
public sealed record ReportTable(
    ReportKind Kind,
    string Title,
    string Scope,
    IReadOnlyList<ReportColumn> Columns,
    IReadOnlyList<ReportRow> Rows,
    ReportRow? Totals,
    IReadOnlyList<string> Notes,
    DateTime GeneratedAt,
    string GeneratedBy);

/// <summary>O que gerar.</summary>
/// <param name="Kind">Qual relatório.</param>
/// <param name="Period">Dias considerados, nos relatórios que pedem período.</param>
/// <param name="CategoryId">Categoria, com as subcategorias, nos relatórios de produtos.</param>
/// <param name="WithoutCategory">Só os produtos sem categoria.</param>
public sealed record ReportRequest(ReportKind Kind, DTOs.DateRange Period, int? CategoryId = null, bool WithoutCategory = false);

/// <summary>Números da tela inicial.</summary>
/// <param name="Products">Produtos ativos.</param>
/// <param name="Variations">Variações à venda.</param>
/// <param name="LowStock">Variações à venda com estoque baixo.</param>
/// <param name="OutOfStock">Variações à venda sem estoque.</param>
/// <param name="Customers">Clientes cadastrados.</param>
/// <param name="Sales">Valores de vendas; nulo para quem não pode ver relatórios.</param>
public sealed record StoreDashboard(int Products, int Variations, int LowStock, int OutOfStock, int Customers, DashboardSales? Sales);

/// <param name="Today">Vendas de hoje.</param>
/// <param name="Month">Vendas do mês.</param>
/// <param name="MonthDiscounts">Descontos dados pelo operador no mês, sem as promoções.</param>
/// <param name="Outstanding">O que falta receber de todas as vendas.</param>
/// <param name="PendingSales">Vendas com algo a receber.</param>
/// <param name="TopSellers">Os mais vendidos do mês, em quantidade.</param>
public sealed record DashboardSales(
    SalesFigure Today, SalesFigure Month, decimal MonthDiscounts, decimal Outstanding, int PendingSales, IReadOnlyList<TopSeller> TopSellers);

/// <summary>Vendas de um período, sem as canceladas e já descontadas as devoluções.</summary>
public sealed record SalesFigure(int Count, decimal Total);

/// <param name="Name">Produto, com tamanho e cor.</param>
/// <param name="Quantity">Quantidade vendida, sem as devoluções.</param>
/// <param name="Unit">Unidade de medida.</param>
/// <param name="Total">Valor vendido.</param>
public sealed record TopSeller(string Name, decimal Quantity, MeasureUnit Unit, decimal Total);
