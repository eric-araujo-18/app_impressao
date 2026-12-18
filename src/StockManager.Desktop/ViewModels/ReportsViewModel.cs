using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;
using LabelStudio.Application.Reports;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Enums;
using StockManager.Desktop.Services;

namespace StockManager.Desktop.ViewModels;

/// <summary>Relatório oferecido na lista da tela.</summary>
public sealed record ReportOption(ReportKind Kind)
{
    public string Title => ReportService.GetTitle(Kind);

    public string Description => ReportService.Describe(Kind);

    /// <summary>Seção da lista: vendas ou estoque.</summary>
    public string Group => Kind >= ReportKind.StockPosition ? "Estoque" : "Vendas";

    public override string ToString() => Title;
}

/// <summary>Linha da tabela: os textos de cada coluna e, na última, os totais.</summary>
/// <param name="Cells">Textos, na ordem das colunas.</param>
/// <param name="IsTotal">Verdadeiro na linha de totais.</param>
/// <param name="Description">O que os leitores de tela anunciam.</param>
public sealed record ReportLine(IReadOnlyList<string> Cells, bool IsTotal, string Description)
{
    public override string ToString() => Description;
}

/// <summary>Relatórios de vendas e de estoque, com filtros, exportação para planilha e impressão com o logotipo da loja.</summary>
public sealed partial class ReportsViewModel : StorePageViewModel
{
    private readonly IReportService _reports;
    private readonly ICategoryService _categories;
    private readonly IStoreSettingsService _store;
    private readonly ISettingsService _settings;
    private readonly IDocumentPrinter _printer;
    private int _version;
    private bool _isListingCategories;

    public ReportsViewModel(
        IReportService reports,
        ICategoryService categories,
        IStoreSettingsService store,
        ISettingsService settings,
        IDocumentPrinter printer,
        TimeProvider clock,
        PageServices services)
        : base(services)
    {
        _reports = reports;
        _categories = categories;
        _store = store;
        _settings = settings;
        _printer = printer;
        Period = new PeriodFilter(clock, PeriodKind.ThisMonth);
        Period.Changed += (_, _) => Refresh();
    }

    public static FileFilter CsvFilter { get; } = new("Planilha CSV", CsvFile.Extension);

    public static IReadOnlyList<ReportOption> SalesReports { get; } =
    [
        new(ReportKind.SalesByDay),
        new(ReportKind.SalesByProduct),
        new(ReportKind.SalesByCustomer),
        new(ReportKind.SalesByMethod),
        new(ReportKind.BestSellers),
        new(ReportKind.LeastSold),
        new(ReportKind.Discounts),
        new(ReportKind.Receivables),
    ];

    public static IReadOnlyList<ReportOption> StockReports { get; } =
    [
        new(ReportKind.StockPosition),
        new(ReportKind.BelowMinimum),
        new(ReportKind.IdleProducts),
        new(ReportKind.Movements),
    ];

    /// <summary>Todos, na ordem da lista: os de vendas e depois os de estoque.</summary>
    public static IReadOnlyList<ReportOption> AllReports { get; } = [.. SalesReports, .. StockReports];

    public PeriodFilter Period { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesPeriod))]
    [NotifyPropertyChangedFor(nameof(UsesCategory))]
    public partial ReportOption Selected { get; set; } = SalesReports[0];

    public bool UsesPeriod => IReportService.UsesPeriod(Selected.Kind);

    /// <summary>O relatório aceita o filtro de categoria e a loja usa categorias.</summary>
    public bool UsesCategory => IReportService.UsesCategory(Selected.Kind) && _settings.Current.Store.UsesCategories;

    [ObservableProperty]
    public partial IReadOnlyList<CategoryOption> Categories { get; private set; } = [CategoryOption.All];

    [ObservableProperty]
    public partial CategoryOption Category { get; set; } = CategoryOption.All;

    /// <summary>O relatório mostrado; nulo enquanto o primeiro é gerado.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    [NotifyPropertyChangedFor(nameof(CountText))]
    [NotifyPropertyChangedFor(nameof(Notes))]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    [NotifyCanExecuteChangedFor(nameof(PrintCommand))]
    public partial ReportTable? Table { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<ReportLine> Lines { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    [NotifyCanExecuteChangedFor(nameof(PrintCommand))]
    public partial bool IsBusy { get; private set; }

    /// <summary>Motivo de o relatório não ter sido gerado.</summary>
    [ObservableProperty]
    public partial string Error { get; private set; } = string.Empty;

    public bool IsEmpty => Table is { Rows.Count: 0 };

    public string CountText => Table?.Rows.Count switch
    {
        null => string.Empty,
        0 => "Nenhuma linha",
        1 => "1 linha",
        var count => $"{count:N0} linhas",
    };

    public string Notes => Table is null ? string.Empty : string.Join(Environment.NewLine, Table.Notes);

    /// <summary>Gera o relatório com os filtros atuais, como fazem as mudanças de filtro e a tecla F5.</summary>
    public Task ReloadAsync() => LoadAsync();

    protected override async Task LoadAsync()
    {
        var version = ++_version;
        IsBusy = true;
        try
        {
            OnPropertyChanged(nameof(UsesCategory));
            IReadOnlyList<CategoryOption> categories = _settings.Current.Store.UsesCategories
                ? await CategoryOption.GetFilterAsync(_categories, Categories)
                : [CategoryOption.All];
            if (version != _version)
            {
                return;
            }

            _isListingCategories = true;
            try
            {
                Categories = categories;
                Category = CategoryOption.Find(categories, Category);
            }
            finally
            {
                _isListingCategories = false;
            }

            var request = new ReportRequest(
                Selected.Kind,
                UsesPeriod ? Period.Range : new DateRange(),
                UsesCategory ? Category.Id : null,
                UsesCategory && Category.WithoutCategory);

            // Os relatórios leem vendas e produtos inteiros: fora da linha da interface, a janela continua respondendo.
            var result = await Task.Run(() => _reports.BuildAsync(request));
            if (version != _version)
            {
                return;
            }

            Error = result.ErrorMessage;
            Table = result.Value;
            Lines = result.Value is { } table ? CreateLines(table) : [];
        }
        finally
        {
            if (version == _version)
            {
                IsBusy = false;
            }
        }
    }

    protected override bool ReloadsForEachUser => true;

    /// <summary>Quem entra depois não vê o relatório de quem saiu: ele é gerado de novo, com as permissões de quem entrou.</summary>
    public override void Abandon()
    {
        _version++;
        Table = null;
        Lines = [];
        Error = string.Empty;
        IsBusy = false;
    }

    partial void OnSelectedChanged(ReportOption value) => Refresh();

    partial void OnCategoryChanged(CategoryOption value)
    {
        // A troca das opções, ao reler as categorias, não deve gerar o relatório de novo.
        if (!_isListingCategories)
        {
            Refresh();
        }
    }

    private static List<ReportLine> CreateLines(ReportTable table)
    {
        var lines = table.Rows.Select(row => CreateLine(table, row, isTotal: false)).ToList();
        if (table.Totals is { } totals)
        {
            lines.Add(CreateLine(table, totals, isTotal: true));
        }

        return lines;
    }

    private static ReportLine CreateLine(ReportTable table, ReportRow row, bool isTotal)
    {
        var cells = row.Cells.Select((value, index) => ReportFormat.ForDisplay(table.Columns[index], value)).ToList();
        var parts = cells
            .Select((text, index) => (Header: table.Columns[index].Header, Text: text))
            .Where(part => part.Text.Length > 0)
            .Select(part => $"{part.Header}: {part.Text}");
        return new ReportLine(cells, isTotal, (isTotal ? "Totais. " : string.Empty) + string.Join(", ", parts));
    }

    private bool CanUse() => !IsBusy && Table is not null;

    [RelayCommand(CanExecute = nameof(CanUse))]
    private async Task ExportAsync()
    {
        var table = Table!;
        await Services.Guard.RunAsync(AccessRight.ExchangeData, "exportar relatórios", async () =>
        {
            var result = await _reports.ExportAsync(table);
            if (!result.Succeeded)
            {
                Services.Notifications.ShowError(result.ErrorMessage);
                return;
            }

            var file = result.Value!;
            if (Services.Files.PickFileToSave($"Exportar {table.Title.ToLowerInvariant()}", file.FileName, CsvFilter) is not { } path)
            {
                return;
            }

            try
            {
                await File.WriteAllBytesAsync(path, file.Content);
                Services.Notifications.ShowSuccess(
                    $"Relatório \"{table.Title}\" gravado em planilha.", "Abrir a pasta", () => AppLifetime.OpenPath(Path.GetDirectoryName(path)!));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Services.Notifications.ShowError(
                    "Não foi possível gravar a planilha. Se um arquivo com esse nome estiver aberto no Excel, feche-o, ou escolha outro nome.");
            }
        });
    }

    [RelayCommand(CanExecute = nameof(CanUse))]
    private async Task PrintAsync()
    {
        var table = Table!;
        var logo = PictureFile.Load(await _store.GetLogoAsync());
        var document = ReportDocument.Create(table, StoreProfile.From(_settings.Current), logo);
        if (_printer.Print(document, table.Title))
        {
            Services.Notifications.ShowSuccess($"Relatório \"{table.Title}\" enviado para a impressora.");
        }
    }
}
