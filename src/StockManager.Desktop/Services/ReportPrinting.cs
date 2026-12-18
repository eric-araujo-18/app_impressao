using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Reports;
using LabelStudio.Domain.Services;

namespace StockManager.Desktop.Services;

/// <summary>Impressão de documentos pela janela de impressão do Windows, que também permite salvar em PDF.</summary>
public interface IDocumentPrinter
{
    /// <param name="document">O que imprimir.</param>
    /// <param name="description">Nome do trabalho na fila da impressora.</param>
    /// <returns>Verdadeiro quando foi enviado; falso quando a pessoa desistiu na janela de impressão.</returns>
    bool Print(FlowDocument document, string description);
}

/// <inheritdoc cref="IDocumentPrinter"/>
public sealed class DocumentPrinter : IDocumentPrinter
{
    private const double Margin = 48;

    public bool Print(FlowDocument document, string description)
    {
        ArgumentNullException.ThrowIfNull(document);
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
        {
            return false;
        }

        // A página e a coluna seguem o papel escolhido na janela, inclusive em paisagem. Documentos com margem própria, como o comprovante
        // em bobina, ficam com ela.
        document.PageWidth = dialog.PrintableAreaWidth;
        document.PageHeight = dialog.PrintableAreaHeight;
        if (double.IsNaN(document.PagePadding.Left))
        {
            document.PagePadding = new Thickness(Margin);
        }

        document.ColumnWidth = double.PositiveInfinity;
        dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, description);
        return true;
    }
}

/// <summary>Relatório no papel: logotipo e dados da loja no cabeçalho, o que foi considerado, a tabela, os totais e as observações.</summary>
public static class ReportDocument
{
    private const double LogoHeight = 56;
    private const int CrowdedColumns = 8;

    private static readonly Brush Ink = Brushes.Black;
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55));
    private static readonly Brush Rule = new SolidColorBrush(Color.FromRgb(0x99, 0x99, 0x99));

    /// <param name="table">Relatório.</param>
    /// <param name="store">Dados da loja.</param>
    /// <param name="logo">Logotipo; nulo quando a loja não tem.</param>
    public static FlowDocument Create(ReportTable table, StoreProfile store, ImageSource? logo)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(store);
        var fontSize = table.Columns.Count > CrowdedColumns ? 9 : 10.5;
        var document = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = fontSize,
            Foreground = Ink,
            Background = Brushes.White,
            ColumnWidth = double.PositiveInfinity,
        };
        document.Blocks.Add(CreateHeader(store, logo));
        document.Blocks.Add(new Paragraph(new Run(table.Title)) { FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 2) });
        document.Blocks.Add(new Paragraph(new Run(table.Scope)) { Margin = new Thickness(0) });
        document.Blocks.Add(new Paragraph(new Run($"Gerado em {table.GeneratedAt:dd/MM/yyyy HH:mm} por {table.GeneratedBy}"))
        {
            Foreground = Muted,
            Margin = new Thickness(0, 2, 0, 12),
        });

        if (table.Rows.Count == 0)
        {
            document.Blocks.Add(new Paragraph(new Run("Nada a mostrar com os filtros escolhidos.")) { FontStyle = FontStyles.Italic });
        }
        else
        {
            document.Blocks.Add(CreateTable(table));
        }

        foreach (var note in table.Notes)
        {
            document.Blocks.Add(new Paragraph(new Run(note)) { Foreground = Muted, FontSize = fontSize - 1, Margin = new Thickness(0, 6, 0, 0) });
        }

        return document;
    }

    private static Table CreateHeader(StoreProfile store, ImageSource? logo)
    {
        var header = new Table { CellSpacing = 0, Margin = new Thickness(0) };
        var row = new TableRow();
        if (logo is not null)
        {
            header.Columns.Add(new TableColumn { Width = new GridLength(LogoHeight * 2.4) });
            var image = new Image { Source = logo, Height = LogoHeight, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
            row.Cells.Add(new TableCell(new BlockUIContainer(image)) { Padding = new Thickness(0, 0, 12, 0) });
        }

        header.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        var details = new Paragraph { Margin = new Thickness(0) };
        details.Inlines.Add(new Run(store.TradeName.Length > 0 ? store.TradeName : store.Name) { FontSize = 15, FontWeight = FontWeights.SemiBold });
        var lines = new[]
        {
            store.TradeName.Length > 0 && store.TradeName != store.Name ? store.Name : string.Empty,
            store.Document.Length > 0 ? $"CNPJ {TaxDocument.Format(store.Document)}" : string.Empty,
            string.Join(" · ", new[] { BrazilianFormat.Phone(store.Phone), store.Address }.Where(part => part.Length > 0)),
        };
        foreach (var line in lines.Where(line => line.Length > 0))
        {
            details.Inlines.Add(new LineBreak());
            details.Inlines.Add(new Run(line) { Foreground = Muted });
        }

        row.Cells.Add(new TableCell(details) { BorderBrush = Rule, BorderThickness = new Thickness(0) });
        header.RowGroups.Add(new TableRowGroup { Rows = { row } });
        return header;
    }

    private static Table CreateTable(ReportTable table)
    {
        var grid = new Table { CellSpacing = 0, Margin = new Thickness(0) };
        foreach (var column in table.Columns)
        {
            grid.Columns.Add(new TableColumn { Width = new GridLength(column.IsNumber ? 1 : 1.6, GridUnitType.Star) });
        }

        var body = new TableRowGroup();
        body.Rows.Add(CreateRow(table.Columns, [.. table.Columns.Select(column => column.Header)], isHeader: true));
        foreach (var row in table.Rows)
        {
            body.Rows.Add(CreateRow(table.Columns, [.. row.Cells.Select((value, index) => ReportFormat.ForDisplay(table.Columns[index], value))], isHeader: false));
        }

        if (table.Totals is { } totals)
        {
            var total = CreateRow(table.Columns, [.. totals.Cells.Select((value, index) => ReportFormat.ForDisplay(table.Columns[index], value))], isHeader: false);
            total.FontWeight = FontWeights.SemiBold;
            foreach (var cell in total.Cells)
            {
                cell.BorderBrush = Ink;
                cell.BorderThickness = new Thickness(0, 1, 0, 0);
            }

            body.Rows.Add(total);
        }

        grid.RowGroups.Add(body);
        return grid;
    }

    private static TableRow CreateRow(IReadOnlyList<ReportColumn> columns, IReadOnlyList<string> texts, bool isHeader)
    {
        var row = new TableRow();
        for (var index = 0; index < columns.Count; index++)
        {
            var paragraph = new Paragraph(new Run(texts[index]))
            {
                Margin = new Thickness(0),
                TextAlignment = columns[index].IsNumber ? TextAlignment.Right : TextAlignment.Left,
            };
            row.Cells.Add(new TableCell(paragraph)
            {
                Padding = new Thickness(3, 2, 3, 2),
                BorderBrush = isHeader ? Ink : Rule,
                BorderThickness = new Thickness(0, 0, 0, isHeader ? 1 : 0.5),
            });
        }

        if (isHeader)
        {
            row.FontWeight = FontWeights.SemiBold;
        }

        return row;
    }
}
