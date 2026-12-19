using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using StockManager.Desktop.ViewModels;
using TextAlignment = System.Windows.TextAlignment;

namespace StockManager.Desktop.Services;

/// <summary>Imprime o comprovante de uma venda no papel escolhido em Ajustes, pela janela de impressão do Windows.</summary>
public sealed class ReceiptPrinter(
    ISaleService sales,
    IStoreSettingsService store,
    ISettingsService settings,
    IDocumentPrinter printer,
    TimeProvider clock)
{
    /// <summary>Relê a venda antes de imprimir, para que devoluções e cancelamentos apareçam no comprovante.</summary>
    /// <returns>Verdadeiro quando foi enviado; falso quando a pessoa desistiu na janela de impressão ou a venda não existe mais.</returns>
    public async Task<bool> PrintAsync(int saleId) =>
        await sales.FindAsync(saleId) is { } sale && await PrintAsync(sale);

    /// <returns>Verdadeiro quando foi enviado; falso quando a pessoa desistiu na janela de impressão.</returns>
    public async Task<bool> PrintAsync(Sale sale)
    {
        ArgumentNullException.ThrowIfNull(sale);
        var options = settings.Current.Store;

        // Nas bobinas o logotipo gastaria papel e nem toda impressora térmica o reproduz bem: só a folha A4 o leva.
        var logo = options.ReceiptPaper == ReceiptPaper.A4 ? PictureFile.Load(await store.GetLogoAsync()) : null;
        var document = ReceiptDocument.Create(
            sale, StoreProfile.From(settings.Current), logo, options.ReceiptPaper, options.ReceiptMessage, clock.GetLocalNow().DateTime);
        return printer.Print(document, $"Comprovante da venda {sale.NumberText}");
    }
}

/// <summary>
/// Comprovante de venda, sem valor fiscal: dados da loja, itens, totais, como o cliente pagou, troco, o que ficou para receber, devoluções,
/// cancelamento e a mensagem da loja. Cabe em bobinas de 80 mm e de 58 mm e em folha A4.
/// </summary>
public static class ReceiptDocument
{
    public const string NotFiscal = "Documento sem valor fiscal";

    private const double LogoHeight = 48;
    private const double MillimetersPerInch = 25.4;
    private const double DevicePixelsPerInch = 96;

    private static readonly Brush Ink = Brushes.Black;
    internal static readonly Brush Rule = new SolidColorBrush(Color.FromRgb(0x77, 0x77, 0x77));

    /// <param name="sale">Venda, com itens, pagamentos e devoluções.</param>
    /// <param name="store">Dados da loja.</param>
    /// <param name="logo">Logotipo; nulo quando não deve sair.</param>
    /// <param name="paper">Papel da impressora do caixa.</param>
    /// <param name="message">Mensagem da loja no pé; vazia para nenhuma.</param>
    /// <param name="printedAt">Momento da impressão, no horário local.</param>
    public static FlowDocument Create(Sale sale, StoreProfile store, ImageSource? logo, ReceiptPaper paper, string message, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(sale);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(message);
        var document = NewDocument(paper);
        AddHeader(document, store, logo, paper != ReceiptPaper.A4);
        AddSale(document, sale);
        AddItems(document, sale);
        AddTotals(document, sale);
        AddPayments(document, sale);
        AddChanges(document, sale);
        AddFooter(document, message, printedAt);
        return document;
    }

    /// <summary>Documento vazio no formato do papel, para este comprovante e os demais impressos da loja.</summary>
    internal static FlowDocument NewDocument(ReceiptPaper paper)
    {
        var isRoll = paper != ReceiptPaper.A4;
        var document = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = paper == ReceiptPaper.Roll58 ? 10 : 11,
            Foreground = Ink,
            Background = Brushes.White,
            ColumnWidth = double.PositiveInfinity,
            PagePadding = new Thickness(isRoll ? 4 : 48),
        };
        if (isRoll)
        {
            // Mesmo numa impressora de folha, o comprovante de bobina sai estreito, como na bobina.
            document.MaxPageWidth = Millimeters(paper == ReceiptPaper.Roll58 ? 58 : 80);
        }

        return document;
    }

    /// <summary>Título do impresso, entre linhas, como "COMPROVANTE DE VENDA".</summary>
    internal static Paragraph Title(string text) => new(new Run(text) { FontWeight = FontWeights.Bold })
    {
        TextAlignment = TextAlignment.Center,
        Margin = new Thickness(0, 8, 0, 4),
        Padding = new Thickness(0, 6, 0, 0),
        BorderBrush = Rule,
        BorderThickness = new Thickness(0, 0.75, 0, 0),
    };

    /// <summary>Tabela de pares com uma linha acima, para separar um bloco do anterior.</summary>
    internal static Table Section()
    {
        var table = Pairs();
        table.Margin = new Thickness(0, 6, 0, 0);
        table.BorderBrush = Rule;
        table.BorderThickness = new Thickness(0, 0.75, 0, 0);
        table.Padding = new Thickness(0, 4, 0, 0);
        return table;
    }

    internal static double Millimeters(double value) => value / MillimetersPerInch * DevicePixelsPerInch;

    internal static void AddHeader(FlowDocument document, StoreProfile store, ImageSource? logo, bool isRoll)
    {
        var alignment = isRoll ? TextAlignment.Center : TextAlignment.Left;
        if (logo is not null)
        {
            var image = new Image { Source = logo, Height = LogoHeight, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
            document.Blocks.Add(new BlockUIContainer(image) { Margin = new Thickness(0, 0, 0, 6) });
        }

        var name = store.TradeName.Length > 0 ? store.TradeName : store.Name;
        var header = new Paragraph { TextAlignment = alignment, Margin = new Thickness(0) };
        if (name.Length > 0)
        {
            header.Inlines.Add(new Run(name) { FontSize = document.FontSize + 3, FontWeight = FontWeights.SemiBold });
        }

        var lines = new[]
        {
            store.TradeName.Length > 0 && store.TradeName != store.Name ? store.Name : string.Empty,
            store.Document.Length > 0 ? $"CNPJ {TaxDocument.Format(store.Document)}" : string.Empty,
            BrazilianFormat.Phone(store.Phone),
            store.Address,
        };
        foreach (var line in lines.Where(line => line.Length > 0))
        {
            if (header.Inlines.Count > 0)
            {
                header.Inlines.Add(new LineBreak());
            }

            header.Inlines.Add(new Run(line));
        }

        if (header.Inlines.Count > 0)
        {
            document.Blocks.Add(header);
        }
    }

    private static void AddSale(FlowDocument document, Sale sale)
    {
        document.Blocks.Add(Title("COMPROVANTE DE VENDA"));
        var details = Pairs();
        AddPair(details, $"Venda {sale.NumberText}", SaleText.Moment(sale.SoldAtUtc));
        if (sale.RegisteredBy.Length > 0)
        {
            AddPair(details, "Vendedor(a)", sale.RegisteredBy);
        }

        AddPair(details, "Cliente", sale.CustomerName);
        document.Blocks.Add(details);
    }

    private static void AddItems(FlowDocument document, Sale sale)
    {
        var items = Pairs();
        items.Margin = new Thickness(0, 6, 0, 0);
        items.BorderBrush = Rule;
        items.BorderThickness = new Thickness(0, 0.75, 0, 0);
        items.Padding = new Thickness(0, 4, 0, 0);
        var rows = new TableRowGroup();
        foreach (var item in sale.Items)
        {
            var description = new Paragraph(new Run(SaleText.Item(item, item.Quantity))) { Margin = new Thickness(0, 3, 0, 0) };
            var details = new List<string> { $"{BrazilianFormat.Money(item.UnitPrice)} cada" };
            if (item.IsWholesale)
            {
                details.Add("atacado");
            }
            else if (item.UnitPrice < item.ListPrice)
            {
                details.Add($"promoção, de {BrazilianFormat.Money(item.ListPrice)}");
            }

            if (item.ProductCode.Length > 0)
            {
                details.Add($"cód. {item.ProductCode}");
            }

            if (item.ReturnedQuantity > 0)
            {
                details.Add($"{SaleText.Quantity(item.ReturnedQuantity, item.Unit)} devolvido");
            }

            description.Inlines.Add(new LineBreak());
            description.Inlines.Add(new Run(string.Join(" · ", details)) { FontSize = document.FontSize - 1 });
            var row = new TableRow();
            row.Cells.Add(new TableCell(description));
            row.Cells.Add(new TableCell(new Paragraph(new Run(BrazilianFormat.Money(item.Total)))
            {
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(0, 3, 0, 0),
            }));
            rows.Rows.Add(row);
        }

        items.RowGroups.Add(rows);
        document.Blocks.Add(items);
    }

    private static void AddTotals(FlowDocument document, Sale sale)
    {
        var totals = Pairs();
        totals.Margin = new Thickness(0, 6, 0, 0);
        totals.BorderBrush = Rule;
        totals.BorderThickness = new Thickness(0, 0.75, 0, 0);
        totals.Padding = new Thickness(0, 4, 0, 0);
        AddPair(totals, "Subtotal", BrazilianFormat.Money(sale.Subtotal));
        if (sale.PromotionDiscount > 0)
        {
            AddPair(totals, "Atacado e promoções", "−" + BrazilianFormat.Money(sale.PromotionDiscount));
        }

        if (sale.ItemDiscount + sale.SaleDiscount > 0)
        {
            AddPair(totals, "Desconto", "−" + BrazilianFormat.Money(sale.ItemDiscount + sale.SaleDiscount));
        }

        var total = AddPair(totals, "TOTAL", BrazilianFormat.Money(sale.Total));
        total.FontWeight = FontWeights.Bold;
        total.FontSize = document.FontSize + 2;
        if (sale.ReturnedTotal > 0)
        {
            AddPair(totals, "Devolvido", "−" + BrazilianFormat.Money(sale.ReturnedTotal));
            AddPair(totals, "Total após devoluções", BrazilianFormat.Money(sale.NetTotal)).FontWeight = FontWeights.SemiBold;
        }

        document.Blocks.Add(totals);
    }

    private static void AddPayments(FlowDocument document, Sale sale)
    {
        if (sale.Payments.Count == 0)
        {
            return;
        }

        var payments = Section();
        AddPair(payments, "Pagamento", string.Empty).FontWeight = FontWeights.SemiBold;
        foreach (var payment in sale.Payments)
        {
            if (payment.IsInstallment)
            {
                AddInstallment(payments, sale, payment, document.FontSize);
                continue;
            }

            AddPair(payments, SaleText.Method(payment), BrazilianFormat.Money(payment.Amount));
            if (payment.InstallmentAmount is { } each)
            {
                AddNote(payments, $"{payment.Installments}x de {BrazilianFormat.Money(each)}", document.FontSize);
            }

            if (payment.Notes.Length > 0)
            {
                AddNote(payments, payment.Notes, document.FontSize);
            }

            if (payment.Outstanding > 0 && sale.Status != SaleStatus.Cancelled)
            {
                AddNote(payments, $"Falta receber {BrazilianFormat.Money(payment.Outstanding)}", document.FontSize);
            }
        }

        if (sale.Outstanding > 0)
        {
            AddPair(payments, "A receber", BrazilianFormat.Money(sale.Outstanding)).FontWeight = FontWeights.SemiBold;
        }

        document.Blocks.Add(payments);
    }

    /// <summary>O carnê aparece uma vez, com o total, e cada parcela embaixo, com o vencimento.</summary>
    private static void AddInstallment(Table payments, Sale sale, SalePayment payment, double fontSize)
    {
        var group = sale.Payments.Where(candidate => candidate.IsInstallment && candidate.Method == payment.Method && candidate.Installments == payment.Installments).ToList();
        if (group[0] == payment)
        {
            AddPair(payments, $"{payment.Method.ToDisplayName()} em {payment.Installments}x", BrazilianFormat.Money(group.Sum(item => item.Amount)));
        }

        var state = sale.Status == SaleStatus.Cancelled ? string.Empty : payment.Outstanding <= 0 ? " · paga" : payment.ReceivedAmount > 0 ? $" · falta {BrazilianFormat.Money(payment.Outstanding)}" : string.Empty;
        AddNote(payments, $"Parcela {payment.InstallmentText} · vence {BrazilianFormat.Date(payment.DueDate)} · {BrazilianFormat.Money(payment.Amount)}{state}", fontSize);
    }

    private static void AddChanges(FlowDocument document, Sale sale)
    {
        foreach (var saleReturn in sale.Returns)
        {
            var text = $"Devolução em {SaleText.Day(saleReturn.ReturnedAtUtc)}: {BrazilianFormat.Money(saleReturn.Amount)}.";
            if (saleReturn.RefundAmount > 0)
            {
                text += $" Devolvido ao cliente: {BrazilianFormat.Money(saleReturn.RefundAmount)}.";
            }

            document.Blocks.Add(new Paragraph(new Run(text)) { Margin = new Thickness(0, 6, 0, 0) });
        }

        if (sale.Status == SaleStatus.Cancelled && sale.CancelledAtUtc is { } cancelledAt)
        {
            document.Blocks.Add(new Paragraph(new Run($"VENDA CANCELADA em {SaleText.Moment(cancelledAt)}. Motivo: {sale.CancellationReason}"))
            {
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 6, 0, 0),
            });
        }

        if (sale.Notes.Length > 0)
        {
            document.Blocks.Add(new Paragraph(new Run($"Observações: {sale.Notes}")) { Margin = new Thickness(0, 6, 0, 0) });
        }
    }

    internal static void AddFooter(FlowDocument document, string message, DateTime printedAt)
    {
        var footer = new Paragraph
        {
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 10, 0, 0),
            Padding = new Thickness(0, 6, 0, 0),
            BorderBrush = Rule,
            BorderThickness = new Thickness(0, 0.75, 0, 0),
        };
        if (message.Length > 0)
        {
            footer.Inlines.Add(new Run(message));
            footer.Inlines.Add(new LineBreak());
        }

        footer.Inlines.Add(new Run(NotFiscal) { FontWeight = FontWeights.SemiBold });
        footer.Inlines.Add(new LineBreak());
        footer.Inlines.Add(new Run($"Impresso em {printedAt.ToString("dd/MM/yyyy HH:mm", MeasurementText.Culture)}") { FontSize = document.FontSize - 1 });
        document.Blocks.Add(footer);
    }

    /// <summary>Tabela de duas colunas: o texto à esquerda e o valor à direita.</summary>
    internal static Table Pairs()
    {
        var table = new Table { CellSpacing = 0, Margin = new Thickness(0) };
        table.Columns.Add(new TableColumn { Width = new GridLength(1.7, GridUnitType.Star) });
        table.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        return table;
    }

    internal static TableRow AddPair(Table table, string label, string value)
    {
        var row = new TableRow();
        row.Cells.Add(new TableCell(new Paragraph(new Run(label)) { Margin = new Thickness(0, 1, 6, 1) }));
        row.Cells.Add(new TableCell(new Paragraph(new Run(value)) { Margin = new Thickness(0, 1, 0, 1), TextAlignment = TextAlignment.Right }));
        Rows(table).Rows.Add(row);
        return row;
    }

    internal static void AddNote(Table table, string text, double fontSize)
    {
        var row = new TableRow { FontSize = fontSize - 1 };
        row.Cells.Add(new TableCell(new Paragraph(new Run(text)) { Margin = new Thickness(8, 0, 0, 1) }) { ColumnSpan = 2 });
        Rows(table).Rows.Add(row);
    }

    private static TableRowGroup Rows(Table table)
    {
        if (table.RowGroups.Count == 0)
        {
            table.RowGroups.Add(new TableRowGroup());
        }

        return table.RowGroups[^1];
    }
}
