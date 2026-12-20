using System.Windows;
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

/// <summary>Imprime o carnê, o comprovante de pagamento de parcelas e o resumo do caixa, no papel escolhido em Ajustes.</summary>
public sealed class FinancePrinter(ISettingsService settings, IDocumentPrinter printer, TimeProvider clock)
{
    private ReceiptPaper Paper => settings.Current.Store.ReceiptPaper;

    private DateTime Now => clock.GetLocalNow().DateTime;

    /// <returns>Verdadeiro quando foi enviado; falso quando a pessoa desistiu ou a venda não tem carnê.</returns>
    public bool PrintCarne(Sale sale)
    {
        ArgumentNullException.ThrowIfNull(sale);
        if (!FinanceDocuments.HasCarne(sale))
        {
            return false;
        }

        var document = FinanceDocuments.CreateCarne(sale, StoreProfile.From(settings.Current), Paper, Now);
        return printer.Print(document, $"Carnê da venda {sale.NumberText}");
    }

    /// <returns>Verdadeiro quando foi enviado; falso quando a pessoa desistiu na janela de impressão.</returns>
    public bool PrintReceipt(ReceiptBatch batch)
    {
        ArgumentNullException.ThrowIfNull(batch);
        var document = FinanceDocuments.CreateReceipt(batch, StoreProfile.From(settings.Current), Paper, settings.Current.Store.ReceiptMessage, Now);
        return printer.Print(document, $"Comprovante de pagamento de {batch.CustomerName}");
    }

    /// <returns>Verdadeiro quando foi enviado; falso quando a pessoa desistiu na janela de impressão.</returns>
    public bool PrintCashSummary(CashSession session, CashSummary summary)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(summary);
        var document = FinanceDocuments.CreateCashSummary(session, summary, StoreProfile.From(settings.Current), Paper, Now);
        return printer.Print(document, $"Resumo do caixa {session.NumberText}");
    }
}

/// <summary>
/// Impressos das contas a receber e do caixa, sem valor fiscal. O carnê tem uma lâmina por parcela, com o canhoto que fica na loja;
/// na bobina as lâminas saem uma embaixo da outra, para cortar.
/// </summary>
public static class FinanceDocuments
{
    /// <summary>Lâminas do carnê por folha A4.</summary>
    public const int SlipsPerPage = 4;

    private static readonly Brush Ink = Brushes.Black;

    public static bool HasCarne(Sale sale)
    {
        ArgumentNullException.ThrowIfNull(sale);
        return sale.Status != SaleStatus.Cancelled && sale.Payments.Exists(payment => payment.IsInstallment);
    }

    /// <param name="sale">Venda com as parcelas e o cliente.</param>
    /// <param name="store">Dados da loja.</param>
    /// <param name="paper">Papel da impressora.</param>
    /// <param name="printedAt">Momento da impressão, no horário local.</param>
    public static FlowDocument CreateCarne(Sale sale, StoreProfile store, ReceiptPaper paper, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(sale);
        ArgumentNullException.ThrowIfNull(store);
        var document = ReceiptDocument.NewDocument(paper);
        var isRoll = paper != ReceiptPaper.A4;
        if (!isRoll)
        {
            document.PagePadding = new Thickness(40, 36, 40, 36);
        }

        var installments = sale.Payments.Where(payment => payment.IsInstallment).ToList();
        for (var index = 0; index < installments.Count; index++)
        {
            Block slip = isRoll ? CreateRollSlip(sale, installments[index], store, document.FontSize) : CreateSheetSlip(sale, installments[index], store, document.FontSize);
            if (index > 0)
            {
                slip.Margin = new Thickness(0, isRoll ? 8 : 14, 0, 0);
                slip.BreakPageBefore = !isRoll && index % SlipsPerPage == 0;
            }

            document.Blocks.Add(slip);
        }

        document.Blocks.Add(new Paragraph(new Run($"{ReceiptDocument.NotFiscal} · Impresso em {printedAt.ToString("dd/MM/yyyy HH:mm", MeasurementText.Culture)}"))
        {
            FontSize = document.FontSize - 2,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0),
        });
        return document;
    }

    /// <param name="batch">Recebimento, com as parcelas pagas.</param>
    /// <param name="store">Dados da loja.</param>
    /// <param name="paper">Papel da impressora.</param>
    /// <param name="message">Mensagem da loja no pé.</param>
    /// <param name="printedAt">Momento da impressão, no horário local.</param>
    public static FlowDocument CreateReceipt(ReceiptBatch batch, StoreProfile store, ReceiptPaper paper, string message, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(batch);
        ArgumentNullException.ThrowIfNull(store);
        var document = ReceiptDocument.NewDocument(paper);
        ReceiptDocument.AddHeader(document, store, null, paper != ReceiptPaper.A4);
        document.Blocks.Add(ReceiptDocument.Title("COMPROVANTE DE PAGAMENTO"));
        var first = batch.First;
        var details = ReceiptDocument.Pairs();
        ReceiptDocument.AddPair(details, "Cliente", batch.CustomerName);
        ReceiptDocument.AddPair(details, "Pago em", BrazilianFormat.Date(first.ReceivedOn));
        ReceiptDocument.AddPair(details, "Forma", first.Method.ToDisplayName());
        if (first.RegisteredBy.Length > 0)
        {
            ReceiptDocument.AddPair(details, "Recebido por", first.RegisteredBy);
        }

        document.Blocks.Add(details);
        var lines = ReceiptDocument.Section();
        foreach (var line in batch.Lines)
        {
            ReceiptDocument.AddPair(lines, Describe(line.Sale, line.Payment), BrazilianFormat.Money(line.Receipt.Amount));
            ReceiptDocument.AddNote(
                lines,
                $"Vencimento {BrazilianFormat.Date(line.Payment.DueDate)} · " + (line.Open > 0 ? $"ainda falta {BrazilianFormat.Money(line.Open)}" : "quitada"),
                document.FontSize);
        }

        var total = ReceiptDocument.AddPair(lines, "TOTAL PAGO", BrazilianFormat.Money(batch.Amount));
        total.FontWeight = FontWeights.Bold;
        total.FontSize = document.FontSize + 2;
        document.Blocks.Add(lines);
        if (first.Notes.Length > 0)
        {
            document.Blocks.Add(new Paragraph(new Run($"Observação: {first.Notes}")) { Margin = new Thickness(0, 6, 0, 0) });
        }

        if (!batch.IsActive && first.ReversedAtUtc is { } reversedAt)
        {
            document.Blocks.Add(new Paragraph(new Run($"PAGAMENTO ESTORNADO em {SaleText.Moment(reversedAt)}. Motivo: {first.ReversalReason}"))
            {
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 6, 0, 0),
            });
        }

        ReceiptDocument.AddFooter(document, message, printedAt);
        return document;
    }

    /// <param name="session">Caixa, com os lançamentos.</param>
    /// <param name="summary">Resumo do caixa.</param>
    /// <param name="store">Dados da loja.</param>
    /// <param name="paper">Papel da impressora.</param>
    /// <param name="printedAt">Momento da impressão, no horário local.</param>
    public static FlowDocument CreateCashSummary(CashSession session, CashSummary summary, StoreProfile store, ReceiptPaper paper, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(store);
        var document = ReceiptDocument.NewDocument(paper);
        ReceiptDocument.AddHeader(document, store, null, paper != ReceiptPaper.A4);
        document.Blocks.Add(ReceiptDocument.Title($"RESUMO DO CAIXA {session.NumberText}"));
        var details = ReceiptDocument.Pairs();
        ReceiptDocument.AddPair(details, "Aberto em", $"{SaleText.Moment(session.OpenedAtUtc)}");
        ReceiptDocument.AddPair(details, "Aberto por", session.OpenedBy);
        if (session.ClosedAtUtc is { } closedAt)
        {
            ReceiptDocument.AddPair(details, "Fechado em", SaleText.Moment(closedAt));
            ReceiptDocument.AddPair(details, "Fechado por", session.ClosedBy);
        }
        else
        {
            ReceiptDocument.AddPair(details, "Situação", "Aberto");
        }

        document.Blocks.Add(details);

        var cash = ReceiptDocument.Section();
        ReceiptDocument.AddPair(cash, "Dinheiro na gaveta", string.Empty).FontWeight = FontWeights.SemiBold;
        ReceiptDocument.AddPair(
            cash,
            session.OpeningSource.Length > 0 ? $"Troco inicial ({session.OpeningSource})" : "Troco inicial",
            BrazilianFormat.Money(summary.Opening));
        ReceiptDocument.AddPair(cash, "(+) Vendas em dinheiro", BrazilianFormat.Money(summary.CashSales));
        ReceiptDocument.AddPair(cash, "(+) Parcelas pagas em dinheiro", BrazilianFormat.Money(summary.CashReceipts));
        ReceiptDocument.AddPair(cash, "(+) Reforços", BrazilianFormat.Money(summary.Additions));
        ReceiptDocument.AddPair(cash, "(−) Sangrias", BrazilianFormat.Money(summary.Withdrawals));
        ReceiptDocument.AddPair(cash, "(−) Despesas", BrazilianFormat.Money(summary.Expenses));
        var expected = session.ExpectedAmount ?? summary.Expected;
        ReceiptDocument.AddPair(cash, "(=) Esperado na gaveta", BrazilianFormat.Money(expected)).FontWeight = FontWeights.Bold;
        if (session.CountedAmount is { } counted)
        {
            ReceiptDocument.AddPair(cash, "Contado no fechamento", BrazilianFormat.Money(counted));
            ReceiptDocument.AddPair(cash, DifferenceLabel(counted - expected), BrazilianFormat.Money(Math.Abs(counted - expected))).FontWeight = FontWeights.SemiBold;
            if (session.LeftInDrawer is { } left)
            {
                ReceiptDocument.AddPair(cash, "Ficou na gaveta", BrazilianFormat.Money(left));
                ReceiptDocument.AddPair(cash, "Retirado no fechamento", BrazilianFormat.Money(counted - left));
            }
        }

        document.Blocks.Add(cash);

        var methods = ReceiptDocument.Section();
        ReceiptDocument.AddPair(methods, "Recebido por forma", string.Empty).FontWeight = FontWeights.SemiBold;
        foreach (var method in summary.Methods)
        {
            ReceiptDocument.AddPair(methods, method.Method.ToDisplayName(), BrazilianFormat.Money(method.Total));
        }

        ReceiptDocument.AddPair(methods, "Total recebido", BrazilianFormat.Money(summary.Received)).FontWeight = FontWeights.Bold;
        document.Blocks.Add(methods);

        var sales = ReceiptDocument.Section();
        ReceiptDocument.AddPair(sales, summary.SalesCount == 1 ? "1 venda" : $"{summary.SalesCount} vendas", BrazilianFormat.Money(summary.SalesTotal));
        ReceiptDocument.AddPair(sales, "Vendido a prazo", BrazilianFormat.Money(summary.Deferred));
        if (summary.Refunds > 0)
        {
            ReceiptDocument.AddPair(sales, "Devolvido a clientes", BrazilianFormat.Money(summary.Refunds));
        }

        document.Blocks.Add(sales);
        if (session.Entries.Count > 0)
        {
            var entries = ReceiptDocument.Section();
            ReceiptDocument.AddPair(entries, "Lançamentos", string.Empty).FontWeight = FontWeights.SemiBold;
            foreach (var entry in session.Entries)
            {
                var label = $"{SaleText.Moment(entry.OccurredAtUtc)[11..]} {entry.Kind.ToDisplayName()}" + (entry.Description.Length > 0 ? $": {entry.Description}" : string.Empty);
                ReceiptDocument.AddPair(entries, label, (entry.Kind == CashEntryKind.Addition ? "+" : "−") + BrazilianFormat.Money(entry.Amount));
            }

            document.Blocks.Add(entries);
        }

        if (session.ClosingNotes.Length > 0)
        {
            document.Blocks.Add(new Paragraph(new Run($"Observações: {session.ClosingNotes}")) { Margin = new Thickness(0, 6, 0, 0) });
        }

        var signature = new Paragraph(new Run("Conferido por: ________________________________")) { Margin = new Thickness(0, 24, 0, 0) };
        document.Blocks.Add(signature);
        ReceiptDocument.AddFooter(document, string.Empty, printedAt);
        return document;
    }

    /// <summary>"Sobra", "Falta" ou "Sem diferença", conforme a contagem.</summary>
    public static string DifferenceLabel(decimal difference) => difference switch
    {
        > 0 => "Sobra no caixa",
        < 0 => "Falta no caixa",
        _ => "Sem diferença",
    };

    private static string Describe(Sale sale, SalePayment payment) => payment.IsInstallment
        ? $"Venda {sale.NumberText}, parcela {payment.InstallmentText}"
        : $"Venda {sale.NumberText}, {payment.Method.ToDisplayName().ToLowerInvariant()}";

    /// <summary>Lâmina de folha: o canhoto da loja à esquerda e a parte do cliente à direita, separados por um tracejado para destacar.</summary>
    private static Table CreateSheetSlip(Sale sale, SalePayment payment, StoreProfile store, double fontSize)
    {
        var table = new Table
        {
            CellSpacing = 0,
            BorderBrush = ReceiptDocument.Rule,
            BorderThickness = new Thickness(0.75),
            FontSize = fontSize,
        };
        table.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        table.Columns.Add(new TableColumn { Width = new GridLength(2.4, GridUnitType.Star) });
        var row = new TableRow();
        var stub = new TableCell { Padding = new Thickness(10, 8, 10, 8), BorderBrush = ReceiptDocument.Rule, BorderThickness = new Thickness(0, 0, 0.75, 0) };
        stub.Blocks.Add(Line("CANHOTO DA LOJA", fontSize - 2, FontWeights.SemiBold));
        stub.Blocks.Add(Line($"Venda {sale.NumberText}", fontSize, FontWeights.Normal));
        stub.Blocks.Add(Line($"Parcela {payment.InstallmentText}", fontSize + 1, FontWeights.Bold));
        stub.Blocks.Add(Line($"Vence {BrazilianFormat.Date(payment.DueDate)}", fontSize, FontWeights.Normal));
        stub.Blocks.Add(Line(BrazilianFormat.Money(payment.Amount), fontSize + 1, FontWeights.Bold));
        stub.Blocks.Add(Line(sale.CustomerName, fontSize - 1, FontWeights.Normal));
        stub.Blocks.Add(Line("Pago em ___/___/______", fontSize - 1, FontWeights.Normal, top: 8));
        row.Cells.Add(stub);

        var main = new TableCell { Padding = new Thickness(14, 8, 12, 8) };
        var name = store.TradeName.Length > 0 ? store.TradeName : store.Name;
        var heading = new Paragraph { Margin = new Thickness(0) };
        heading.Inlines.Add(new Run(name.Length > 0 ? name : "Carnê de pagamento") { FontSize = fontSize + 3, FontWeight = FontWeights.SemiBold });
        heading.Inlines.Add(new Run(name.Length > 0 ? "   CARNÊ DE PAGAMENTO" : string.Empty) { FontSize = fontSize - 1, FontWeight = FontWeights.SemiBold });
        main.Blocks.Add(heading);
        var contact = string.Join(" · ", new[] { BrazilianFormat.Phone(store.Phone), store.Address }.Where(part => part.Length > 0));
        if (contact.Length > 0)
        {
            main.Blocks.Add(Line(contact, fontSize - 2, FontWeights.Normal));
        }

        var fields = ReceiptDocument.Pairs();
        fields.Margin = new Thickness(0, 6, 0, 0);
        ReceiptDocument.AddPair(fields, "Cliente", CustomerLine(sale));
        ReceiptDocument.AddPair(fields, "Venda", $"{sale.NumberText} de {SaleText.Day(sale.SoldAtUtc)}");
        ReceiptDocument.AddPair(fields, "Parcela", payment.InstallmentText).FontWeight = FontWeights.SemiBold;
        ReceiptDocument.AddPair(fields, "Vencimento", BrazilianFormat.Date(payment.DueDate)).FontWeight = FontWeights.Bold;
        var amount = ReceiptDocument.AddPair(fields, "Valor", BrazilianFormat.Money(payment.Amount));
        amount.FontWeight = FontWeights.Bold;
        amount.FontSize = fontSize + 2;
        main.Blocks.Add(fields);
        main.Blocks.Add(payment.Outstanding <= 0
            ? Line("PARCELA PAGA", fontSize, FontWeights.Bold, top: 8)
            : Line("Pago em ___/___/______      Valor pago R$ ____________      Recebido por ______________", fontSize - 1, FontWeights.Normal, top: 10));
        row.Cells.Add(main);
        table.RowGroups.Add(new TableRowGroup());
        table.RowGroups[0].Rows.Add(row);
        return table;
    }

    /// <summary>Lâmina de bobina: tudo numa coluna, com a linha de corte no fim.</summary>
    private static Section CreateRollSlip(Sale sale, SalePayment payment, StoreProfile store, double fontSize)
    {
        var section = new Section();
        var name = store.TradeName.Length > 0 ? store.TradeName : store.Name;
        if (name.Length > 0)
        {
            section.Blocks.Add(new Paragraph(new Run(name) { FontWeight = FontWeights.SemiBold, FontSize = fontSize + 2 }) { TextAlignment = TextAlignment.Center, Margin = new Thickness(0) });
        }

        section.Blocks.Add(new Paragraph(new Run("CARNÊ DE PAGAMENTO") { FontWeight = FontWeights.Bold }) { TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 2, 0, 4) });
        var fields = ReceiptDocument.Pairs();
        ReceiptDocument.AddPair(fields, "Cliente", CustomerLine(sale));
        ReceiptDocument.AddPair(fields, "Venda", sale.NumberText);
        ReceiptDocument.AddPair(fields, "Parcela", payment.InstallmentText).FontWeight = FontWeights.SemiBold;
        ReceiptDocument.AddPair(fields, "Vencimento", BrazilianFormat.Date(payment.DueDate)).FontWeight = FontWeights.Bold;
        ReceiptDocument.AddPair(fields, "Valor", BrazilianFormat.Money(payment.Amount)).FontWeight = FontWeights.Bold;
        section.Blocks.Add(fields);
        section.Blocks.Add(payment.Outstanding <= 0
            ? Line("PARCELA PAGA", fontSize, FontWeights.Bold, top: 6)
            : Line("Pago em ___/___/____  R$ ________", fontSize - 1, FontWeights.Normal, top: 8));
        section.Blocks.Add(new Paragraph(new Run("- - - - - - - - - corte aqui - - - - - - - - -") { FontSize = fontSize - 2 })
        {
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0),
        });
        return section;
    }

    private static string CustomerLine(Sale sale) =>
        sale.Customer is { Document.Length: > 0 } customer ? $"{sale.CustomerName} · {TaxDocument.Format(customer.Document)}" : sale.CustomerName;

    private static Paragraph Line(string text, double fontSize, FontWeight weight, double top = 0) =>
        new(new Run(text) { FontSize = fontSize, FontWeight = weight, Foreground = Ink }) { Margin = new Thickness(0, top, 0, 2) };
}
