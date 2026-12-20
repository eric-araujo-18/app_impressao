using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Enums;
using StockManager.Desktop.ViewModels.Dialogs;

namespace StockManager.Desktop.ViewModels;

/// <summary>Uma das planilhas que a loja pode exportar.</summary>
public sealed record ExportOption(ExportKind Kind, string Description)
{
    public string Title => ExportService.GetTitle(Kind);

    public override string ToString() => Title;
}

/// <summary>Um dos cadastros que a loja pode importar.</summary>
public sealed record ImportOption(ImportKind Kind, string Title, string Description)
{
    public override string ToString() => Title;
}

/// <summary>
/// Planilhas: exportar os dados da loja em CSV, que abre direto no Excel, e importar produtos, categorias e clientes de pastas de trabalho do
/// Excel ou de CSV. A importação sempre mostra uma prévia linha por linha, e nada é gravado antes da confirmação.
/// </summary>
public sealed partial class ExchangeViewModel : StorePageViewModel
{
    public static readonly FileFilter CsvFilter = new("Planilha CSV", CsvFile.Extension);

    /// <summary>Planilhas que a importação lê: as do Excel e as CSV, num filtro só.</summary>
    public static readonly FileFilter ImportFilter = new("Planilha do Excel ou CSV", XlsxFile.Extension)
    {
        OtherExtensions = [XlsxFile.MacroExtension, CsvFile.Extension],
    };

    public static readonly FileFilter TemplateFilter = new("Pasta de Trabalho do Excel", XlsxFile.Extension);

    private readonly IExportService _exports;
    private readonly IImportService _imports;

    public ExchangeViewModel(IExportService exports, IImportService imports, TimeProvider clock, PageServices services)
        : base(services)
    {
        _exports = exports;
        _imports = imports;
        Period = new PeriodFilter(clock, PeriodKind.ThisMonth);
    }

    /// <summary>Cadastros e posição do estoque, sempre completos.</summary>
    public static IReadOnlyList<ExportOption> RegisterExports { get; } =
    [
        new(ExportKind.Products, "Uma linha por variação, com as mesmas colunas da importação."),
        new(ExportKind.Categories, "Categorias e subcategorias."),
        new(ExportKind.Customers, "Dados de contato e endereço."),
        new(ExportKind.Stock, "Saldo de cada variação, situação e valor do estoque."),
        new(ExportKind.Suppliers, "Contato, condições de pagamento, prazo de entrega e última compra de cada fornecedor."),
    ];

    /// <summary>O que aconteceu no período escolhido.</summary>
    public static IReadOnlyList<ExportOption> PeriodExports { get; } =
    [
        new(ExportKind.Movements, "Entradas, saídas, ajustes e vendas, na ordem em que aconteceram."),
        new(ExportKind.Sales, "Uma linha por venda, com descontos, devoluções e situação do pagamento."),
        new(ExportKind.SaleItems, "Uma linha por produto vendido."),
        new(ExportKind.Payments, "Formas de pagamento informadas em cada venda. Nenhum dado de cartão é guardado."),
        new(ExportKind.Purchases, "Entradas de mercadoria, com fornecedor, nota fiscal e custo de cada item."),
        new(ExportKind.Receivables, "Parcelas com vencimento no período: valor, quanto já foi pago, quanto falta e os dias de atraso."),
        new(ExportKind.Receipts, "Parcelas recebidas no período, com a forma de pagamento; os estornos aparecem marcados."),
        new(ExportKind.Payables, "Contas a pagar com vencimento no período, por fornecedor e categoria."),
        new(ExportKind.PayablePayments, "Contas pagas no período, com a forma de pagamento e se o dinheiro saiu do caixa."),
        new(ExportKind.CashSessions, "Caixas abertos no período: troco, reforços, sangrias, despesas, esperado, contado e diferença."),
        new(ExportKind.CashEntries, "Reforços, sangrias e despesas lançados nos caixas do período."),
    ];

    public static IReadOnlyList<ImportOption> ImportOptions { get; } =
    [
        new(ImportKind.Products, "Produtos", "Inclui produtos e variações com estoque inicial, ou atualiza os cadastrados. O saldo dos já cadastrados não muda."),
        new(ImportKind.Categories, "Categorias", "Inclui categorias e subcategorias, ou ativa e desativa as cadastradas."),
        new(ImportKind.Customers, "Clientes", "Inclui clientes ou atualiza os cadastrados, reconhecidos pelo CPF ou CNPJ, ou pelo nome."),
    ];

    /// <summary>Período das movimentações, vendas, compras, contas e caixas.</summary>
    public PeriodFilter Period { get; }

    /// <summary>Uma exportação ou leitura de planilha em andamento.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveTemplateCommand))]
    public partial bool IsBusy { get; private set; }

    /// <summary>Custos só saem para quem pode vê-los.</summary>
    public string CostsNote => Services.Access.Has(AccessRight.ViewCosts)
        ? "Produtos, estoque e itens vendidos saem com os custos."
        : "Seu usuário não vê custos: eles não saem nas planilhas nem entram pela importação.";

    protected override Task LoadAsync()
    {
        OnPropertyChanged(nameof(CostsNote));
        return Task.CompletedTask;
    }

    private bool CanWork() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task ExportAsync(ExportOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        IsBusy = true;
        try
        {
            var period = IExportService.UsesPeriod(option.Kind) ? Period.Range : new DateRange();
            var result = await Task.Run(() => _exports.ExportAsync(option.Kind, period));
            if (!result.Succeeded)
            {
                Services.Notifications.ShowError(result.ErrorMessage);
                return;
            }

            var file = result.Value!;
            if (Services.Files.PickFileToSave($"Exportar {option.Title.ToLowerInvariant()}", file.FileName, CsvFilter) is not { } path)
            {
                return;
            }

            if (await SaveAsync(path, file.Content))
            {
                var rows = file.Rows switch
                {
                    0 => "sem nenhuma linha: não há dados no período",
                    1 => "com 1 linha",
                    _ => $"com {file.Rows:N0} linhas",
                };
                Services.Notifications.ShowSuccess($"Planilha de {option.Title.ToLowerInvariant()} gravada, {rows}.", "Abrir a pasta", () => OpenFolder(path));
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task ImportAsync(ImportOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        await Services.Guard.RunAsync(ImportService.GetRight(option.Kind), $"importar {option.Title.ToLowerInvariant()}", () => OpenImportAsync(option));
    }

    [RelayCommand(CanExecute = nameof(CanWork))]
    private async Task SaveTemplateAsync(ImportOption option)
    {
        ArgumentNullException.ThrowIfNull(option);
        var template = _imports.GetTemplate(option.Kind);
        if (Services.Files.PickFileToSave($"Baixar o modelo de {option.Title.ToLowerInvariant()}", template.FileName, TemplateFilter) is { } path
            && await SaveAsync(path, template.Content))
        {
            Services.Notifications.ShowSuccess(
                "Modelo gravado. Troque os exemplos pelos seus dados no Excel, salve e importe aqui.", "Abrir a pasta", () => OpenFolder(path));
        }
    }

    /// <summary>Lê a planilha e abre a associação de colunas e a prévia, ainda dentro da autorização, se ela foi pedida.</summary>
    private async Task OpenImportAsync(ImportOption option)
    {
        if (Services.Files.PickFileToOpen($"Importar {option.Title.ToLowerInvariant()}", ImportFilter) is not { } path)
        {
            return;
        }

        IsBusy = true;
        OperationResult<CsvTable> table;
        try
        {
            table = await Task.Run(() => Read(path, option.Kind));
        }
        finally
        {
            IsBusy = false;
        }

        if (!table.Succeeded)
        {
            Services.Notifications.ShowError(table.ErrorMessage);
            return;
        }

        var dialog = new ImportDialogViewModel(option, Path.GetFileName(path), table.Value!, _imports);
        if (await Services.Dialogs.ShowAsync(dialog) is { } summary)
        {
            Services.Notifications.ShowSuccess(ImportDialogViewModel.Describe(summary));
        }
    }

    /// <summary>Lê o arquivo mesmo aberto no Excel, que costuma mantê-lo em uso.</summary>
    private OperationResult<CsvTable> Read(string path, ImportKind kind)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > CsvReader.MaxBytes)
            {
                return Operation.Failure<CsvTable>(
                    "csv.size", $"O arquivo passa de {CsvReader.MaxBytes / 1024 / 1024} MB. Divida a planilha em arquivos menores.");
            }

            using var memory = new MemoryStream((int)stream.Length);
            stream.CopyTo(memory);
            return _imports.Read(memory.ToArray(), kind);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Operation.Failure<CsvTable>("csv.read", "Não foi possível ler o arquivo. Confira se ele ainda existe e se há permissão para abri-lo.");
        }
    }

    private async Task<bool> SaveAsync(string path, byte[] content)
    {
        try
        {
            await File.WriteAllBytesAsync(path, content);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Services.Notifications.ShowError(
                "Não foi possível gravar a planilha. Se um arquivo com esse nome estiver aberto no Excel, feche-o, ou escolha outro nome.");
            return false;
        }
    }

    private static void OpenFolder(string path) => AppLifetime.OpenPath(Path.GetDirectoryName(path)!);
}
