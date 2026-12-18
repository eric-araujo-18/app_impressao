using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using LabelStudio.Application.Reports;
using StockManager.Desktop.ViewModels;

namespace StockManager.Desktop.Views;

/// <summary>Relatórios. Cada um tem as próprias colunas, montadas aqui quando o relatório muda.</summary>
public partial class ReportsView : UserControl
{
    private ReportsViewModel? _viewModel;
    private IReadOnlyList<ReportColumn>? _columns;

    public ReportsView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) => Attach(e.NewValue as ReportsViewModel);
    }

    private void Attach(ReportsViewModel? viewModel)
    {
        _viewModel?.PropertyChanged -= OnChanged;
        _viewModel = viewModel;
        _viewModel?.PropertyChanged += OnChanged;
        BuildColumns();
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReportsViewModel.Table))
        {
            BuildColumns();
        }
    }

    private void BuildColumns()
    {
        var columns = _viewModel?.Table?.Columns;
        if (columns is null || (_columns is not null && columns.SequenceEqual(_columns)))
        {
            return;
        }

        _columns = columns;
        Table.Columns.Clear();
        for (var index = 0; index < columns.Count; index++)
        {
            var column = columns[index];
            Table.Columns.Add(new DataGridTextColumn
            {
                Header = column.Header,
                Binding = new Binding($"{nameof(ReportLine.Cells)}[{index}]") { Mode = BindingMode.OneTime },
                ElementStyle = (Style)FindResource(column.IsNumber ? "Cell.Number" : "Cell.Text"),
                HeaderStyle = column.IsNumber ? (Style)FindResource("Header.Number") : null,
                Width = column.IsNumber ? DataGridLength.Auto : new DataGridLength(1, DataGridLengthUnitType.Star),
                MinWidth = column.IsNumber ? 80 : 110,
            });
        }
    }
}
