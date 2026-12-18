using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LabelStudio.Application.DTOs;
using LabelStudio.Application.Exchange;
using StockManager.Desktop.Controls;

namespace StockManager.Desktop.ViewModels.Dialogs;

/// <summary>Uma coluna da planilha e o campo do cadastro que ela preenche.</summary>
public sealed partial class ImportColumnRow : ObservableObject
{
    public ImportColumnRow(int index, string header, string sample, IReadOnlyList<Choice<string>> fields, Choice<string> field)
    {
        Index = index;
        Header = header;
        Sample = sample;
        Fields = fields;
        Field = field;
    }

    public int Index { get; }

    public string Header { get; }

    /// <summary>Alguns valores da coluna, para reconhecer o que ela tem.</summary>
    public string Sample { get; }

    public IReadOnlyList<Choice<string>> Fields { get; }

    /// <summary>Campo escolhido; o de chave vazia é "Não importar".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsImported))]
    public partial Choice<string> Field { get; set; }

    public bool IsImported => Field.Value.Length > 0;

    /// <summary>Texto que os leitores de tela anunciam quando a linha aparece.</summary>
    public override string ToString() => $"Coluna {Header}: {Field.Name}";
}

/// <summary>Uma linha da planilha na prévia.</summary>
public sealed record ImportPreviewRow(ImportRow Row)
{
    public int Line => Row.Line;

    public string Item => Row.Item;

    public string Status => Row.Action switch
    {
        ImportAction.Add => "Novo",
        ImportAction.Update => "Atualizar",
        ImportAction.Unchanged => "Sem mudança",
        ImportAction.Skip => "Ignorado",
        _ => "Erro",
    };

    public BadgeTone Tone => Row.Action switch
    {
        ImportAction.Add => BadgeTone.Success,
        ImportAction.Update => BadgeTone.Info,
        ImportAction.Error => BadgeTone.Danger,
        _ => BadgeTone.Neutral,
    };

    public string Details => Row.Details;

    /// <summary>Erros e avisos da linha, um por frase.</summary>
    public string Problems => string.Join(" ", Row.Issues.Select(issue => issue.Message));

    public bool HasProblems => Row.Issues.Count > 0;

    public bool HasErrors => Row.HasErrors;

    public bool HasWarnings => Row.HasWarnings;

    public override string ToString() => $"Linha {Line}, {Status}: {Item}. {Details} {Problems}".TrimEnd();
}

/// <summary>Quais linhas da prévia aparecem.</summary>
public enum PreviewFilter
{
    All,
    Problems,
    Changes,
}

/// <summary>
/// Importação em dois passos: associar as colunas da planilha aos campos e conferir a prévia linha por linha. Só a confirmação na prévia
/// grava, e o que ela grava é exatamente o que foi mostrado.
/// </summary>
public sealed partial class ImportDialogViewModel : DialogViewModel<ImportSummary>
{
    private static readonly Choice<string> NotImported = new(string.Empty, "Não importar");

    private readonly IImportService _imports;
    private readonly CsvTable _table;
    private ImportRequest? _request;
    private bool _isMapping;

    public ImportDialogViewModel(ImportOption option, string fileName, CsvTable table, IImportService imports)
    {
        ArgumentNullException.ThrowIfNull(option);
        ArgumentNullException.ThrowIfNull(table);
        Option = option;
        _table = table;
        _imports = imports;
        var fields = imports.GetFields(option.Kind);
        FieldChoices = [NotImported, .. fields.Select(field => new Choice<string>(field.Key, field.Name, field.Hint))];
        var suggested = imports.SuggestColumns(option.Kind, table);
        Columns =
        [
            .. table.Headers.Select((header, index) =>
            {
                var key = suggested.FirstOrDefault(pair => pair.Value == index).Key;
                var field = FieldChoices.FirstOrDefault(choice => key is not null && choice.Value == key) ?? NotImported;
                return new ImportColumnRow(index, header, table.GetSample(index), FieldChoices, field);
            }),
        ];
        foreach (var column in Columns)
        {
            column.PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName == nameof(ImportColumnRow.Field))
                {
                    OnFieldChosen((ImportColumnRow)sender!);
                }
            };
        }

        var rows = table.Rows.Count == 1 ? "1 linha" : $"{table.Rows.Count:N0} linhas";
        FileText = $"{fileName} · {rows} · {table.EncodingName} · separador {table.SeparatorName}";
        Mode = Modes[0];
    }

    public override string Title => $"Importar {Option.Title.ToLowerInvariant()}";

    public override double Width => 1000;

    public override bool IsTall => true;

    public override ICommand? AcceptCommand => IsPreviewing ? ImportCommand : PreviewCommand;

    public ImportOption Option { get; }

    /// <summary>Nome do arquivo, linhas, codificação e separador reconhecidos.</summary>
    public string FileText { get; }

    public IReadOnlyList<Choice<string>> FieldChoices { get; }

    public IReadOnlyList<ImportColumnRow> Columns { get; }

    public static IReadOnlyList<Choice<ImportMode>> Modes { get; } =
    [
        new(ImportMode.AddAndUpdate, "Incluir os novos e atualizar os cadastrados"),
        new(ImportMode.AddOnly, "Só incluir os novos"),
        new(ImportMode.UpdateOnly, "Só atualizar os cadastrados"),
    ];

    [ObservableProperty]
    public partial Choice<ImportMode> Mode { get; set; }

    public static IReadOnlyList<Choice<PreviewFilter>> Filters { get; } =
    [
        new(PreviewFilter.All, "Todas as linhas"),
        new(PreviewFilter.Problems, "Com erro ou aviso"),
        new(PreviewFilter.Changes, "Novas e atualizadas"),
    ];

    [ObservableProperty]
    public partial Choice<PreviewFilter> Filter { get; set; } = Filters[0];

    /// <summary>Segundo passo: a prévia está à mostra.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AcceptCommand))]
    public partial bool IsPreviewing { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviewCommand))]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    [NotifyCanExecuteChangedFor(nameof(BackCommand))]
    public partial bool IsBusy { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SummaryText))]
    [NotifyPropertyChangedFor(nameof(Guidance))]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    public partial ImportPreview? Preview { get; private set; }

    /// <summary>Linhas da prévia que o filtro deixa à mostra. Trocadas de uma vez: uma planilha pode ter milhares delas.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ImportPreviewRow> Rows { get; private set; } = [];

    /// <summary>Problemas da associação de colunas ou da gravação.</summary>
    [ObservableProperty]
    public partial string Error { get; private set; } = string.Empty;

    /// <summary>Aviso que não impede nada, como a prévia refeita porque os dados mudaram.</summary>
    [ObservableProperty]
    public partial string Notice { get; private set; } = string.Empty;

    public string SummaryText => Preview is not { } preview ? string.Empty : $"{Count(preview.Rows.Count, "linha", "linhas")}: " + string.Join(" · ", new[]
    {
        Count(preview.Added, "nova", "novas"),
        Count(preview.Updated, "atualizada", "atualizadas"),
        Count(preview.Unchanged, "sem mudança", "sem mudança"),
        Count(preview.Skipped, "ignorada", "ignoradas"),
        Count(preview.Errors, "com erro", "com erro"),
        Count(preview.Warnings, "com aviso", "com aviso"),
    }.Where(part => part.Length > 0));

    /// <summary>O que fazer a seguir, conforme a prévia.</summary>
    public string Guidance => Preview switch
    {
        null => string.Empty,
        { Errors: > 0 } => "Corrija as linhas com erro na planilha e importe de novo. Nada é gravado enquanto houver erros.",
        { CanImport: false } => "Não há nada para incluir nem atualizar.",
        _ => "Confira as linhas e clique em Importar. Tudo é gravado de uma vez: se algo falhar, nada muda.",
    };

    /// <summary>Texto do resumo mostrado depois da importação.</summary>
    public static string Describe(ImportSummary summary)
    {
        ArgumentNullException.ThrowIfNull(summary);
        var parts = new[] { Count(summary.Added, "linha incluída", "linhas incluídas"), Count(summary.Updated, "linha atualizada", "linhas atualizadas") }
            .Where(part => part.Length > 0);
        return $"Importação concluída: {string.Join(" e ", parts)}.";
    }

    /// <summary>A planilha mudou de associação: a prévia anterior deixa de valer.</summary>
    partial void OnModeChanged(Choice<ImportMode> value) => Error = string.Empty;

    partial void OnFilterChanged(Choice<PreviewFilter> value) => ShowRows();

    private bool CanPreview() => !IsBusy;

    private bool CanImport() => !IsBusy && Preview is { CanImport: true };

    private bool CanGoBack() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanPreview))]
    private async Task PreviewAsync()
    {
        _request = new ImportRequest(
            Option.Kind,
            _table,
            Columns.Where(column => column.IsImported).ToDictionary(column => column.Field.Value, column => column.Index),
            Mode.Value);
        Notice = string.Empty;
        await RunPreviewAsync(_request);
    }

    [RelayCommand(CanExecute = nameof(CanImport))]
    private async Task ImportAsync()
    {
        if (_request is not { } request || Preview is not { } preview)
        {
            return;
        }

        IsBusy = true;
        OperationResult<ImportSummary> result;
        try
        {
            result = await Task.Run(() => _imports.ImportAsync(request, preview));
        }
        finally
        {
            IsBusy = false;
        }

        if (result.Succeeded)
        {
            Close(result.Value);
            return;
        }

        // Alguém mudou os dados depois da prévia: ela é refeita, para conferir de novo o que vai mudar.
        if (result.Issues.Any(issue => issue.Code == "import.changed"))
        {
            await RunPreviewAsync(request);
            Notice = "Os dados mudaram depois da prévia, aqui ou no LabelStudio. A prévia foi refeita: confira de novo antes de importar.";
            return;
        }

        Error = result.ErrorMessage;
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        IsPreviewing = false;
        Preview = null;
        Rows = [];
        (Error, Notice) = (string.Empty, string.Empty);
    }

    private async Task RunPreviewAsync(ImportRequest request)
    {
        IsBusy = true;
        Error = string.Empty;
        try
        {
            var result = await Task.Run(() => _imports.PreviewAsync(request));
            if (!result.Succeeded)
            {
                Error = result.ErrorMessage;
                return;
            }

            Preview = result.Value;
            var filter = Preview!.Errors + Preview.Warnings > 0 ? Filters[1] : Filters[0];
            if (Filter == filter)
            {
                ShowRows();
            }
            else
            {
                Filter = filter;
            }

            IsPreviewing = true;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ShowRows() => Rows = Preview is not { } preview ? [] :
    [
        .. preview.Rows
            .Where(row => Filter.Value switch
            {
                PreviewFilter.Problems => row.Issues.Count > 0,
                PreviewFilter.Changes => row.Action is ImportAction.Add or ImportAction.Update,
                _ => true,
            })
            .Select(row => new ImportPreviewRow(row)),
    ];

    /// <summary>Um campo só pode vir de uma coluna: escolhê-lo em outra tira da anterior.</summary>
    private void OnFieldChosen(ImportColumnRow chosen)
    {
        if (_isMapping)
        {
            return;
        }

        _isMapping = true;
        try
        {
            Error = string.Empty;
            foreach (var other in Columns.Where(column => column != chosen && column.IsImported && column.Field.Value == chosen.Field.Value))
            {
                other.Field = NotImported;
            }
        }
        finally
        {
            _isMapping = false;
        }
    }

    private static string Count(int count, string singular, string plural) => count switch
    {
        0 => string.Empty,
        1 => $"1 {singular}",
        _ => $"{count:N0} {plural}",
    };
}
