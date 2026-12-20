using LabelStudio.Application.DTOs;
using LabelStudio.Application.Interfaces.Persistence;
using LabelStudio.Application.Services;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Exchange;

/// <summary>
/// Importação de planilhas: ler o arquivo, associar as colunas, ver a prévia linha por linha e confirmar. Nada é gravado antes da confirmação,
/// e a gravação é uma única transação: ou entra tudo, ou nada.
/// </summary>
public interface IImportService
{
    /// <summary>Colunas que a importação entende; as de custo só para quem pode ver custos.</summary>
    IReadOnlyList<ImportField> GetFields(ImportKind kind);

    /// <summary>
    /// Lê uma pasta de trabalho do Excel ou um CSV, pelo conteúdo. No Excel, escolhe a aba e a linha do cabeçalho com mais colunas
    /// reconhecidas; no CSV, reconhece a codificação e o separador.
    /// </summary>
    OperationResult<CsvTable> Read(byte[] content, ImportKind kind);

    /// <summary>Coluna da planilha para cada campo, pelos nomes dos cabeçalhos.</summary>
    IReadOnlyDictionary<string, int> SuggestColumns(ImportKind kind, CsvTable table);

    Task<OperationResult<ImportPreview>> PreviewAsync(ImportRequest request, CancellationToken cancellationToken = default);

    /// <summary>Grava exatamente o que a prévia mostrou; se os dados mudaram desde então, nada é gravado.</summary>
    /// <param name="request">O mesmo pedido da prévia.</param>
    /// <param name="confirmed">A prévia que a pessoa conferiu.</param>
    /// <param name="cancellationToken">Cancelamento.</param>
    Task<OperationResult<ImportSummary>> ImportAsync(ImportRequest request, ImportPreview confirmed, CancellationToken cancellationToken = default);

    /// <summary>Pasta de trabalho do Excel modelo, com os cabeçalhos e linhas de exemplo.</summary>
    XlsxFile GetTemplate(ImportKind kind);
}

/// <inheritdoc cref="IImportService"/>
public sealed class ImportService(
    ICatalogRepository catalog,
    ICategoryRepository categories,
    ICustomerRepository customers,
    IImportRepository imports,
    ISettingsService settings,
    StoreEvents events,
    AccessControl access,
    TimeProvider clock) : IImportService
{
    /// <summary>Permissão do cadastro que a planilha altera, além da de importar e exportar.</summary>
    public static AccessRight GetRight(ImportKind kind) => kind == ImportKind.Customers ? AccessRight.ManageCustomers : AccessRight.EditProducts;

    public IReadOnlyList<ImportField> GetFields(ImportKind kind) =>
        [.. ImportFields.For(kind).Where(field => !field.IsCost || access.Has(AccessRight.ViewCosts))];

    /// <summary>Colunas que, no modelo, ficam formatadas como texto: o Excel tiraria os zeros à esquerda dos códigos digitados nelas.</summary>
    private static readonly HashSet<string> TextFields =
    [
        ImportFields.Product.Id,
        ImportFields.Product.Code,
        ImportFields.Product.VariationCode,
        ImportFields.Product.Barcode,
        ImportFields.Customer.Document,
        ImportFields.Customer.Phone,
        ImportFields.Customer.WhatsApp,
        ImportFields.Customer.PostalCode,
    ];

    public OperationResult<CsvTable> Read(byte[] content, ImportKind kind)
    {
        var fields = GetFields(kind);
        return SpreadsheetReader.Read(content, headers => ImportFields.Suggest(fields, headers).Count);
    }

    public IReadOnlyDictionary<string, int> SuggestColumns(ImportKind kind, CsvTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return ImportFields.Suggest(GetFields(kind), table.Headers);
    }

    public async Task<OperationResult<ImportPreview>> PreviewAsync(ImportRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await CheckAsync(request, cancellationToken) is { Succeeded: false } refused)
        {
            return Operation.Failure<ImportPreview>(refused.Issues);
        }

        var (preview, _) = await PlanAsync(request, cancellationToken);
        return Operation.Success(preview);
    }

    public async Task<OperationResult<ImportSummary>> ImportAsync(
        ImportRequest request, ImportPreview confirmed, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(confirmed);
        if (await CheckAsync(request, cancellationToken) is { Succeeded: false } refused)
        {
            return Operation.Failure<ImportSummary>(refused.Issues);
        }

        var (preview, batch) = await PlanAsync(request, cancellationToken);
        if (preview.Signature != confirmed.Signature)
        {
            return Operation.Failure<ImportSummary>(
                "import.changed", "Os dados mudaram depois da prévia, aqui ou no LabelStudio. Veja a prévia de novo antes de importar.");
        }

        if (!preview.CanImport)
        {
            return preview.Errors > 0
                ? Operation.Failure<ImportSummary>("import.errors", "Corrija as linhas com erro antes de importar.")
                : Operation.Failure<ImportSummary>("import.nothing", "Não há nada para incluir nem para atualizar.");
        }

        var issues = await imports.SaveAsync(batch, cancellationToken);
        if (issues.HasErrors())
        {
            return Operation.Failure<ImportSummary>(issues);
        }

        events.NotifyChanged();
        return Operation.Success(new ImportSummary(preview.Added, preview.Updated, preview.Unchanged, preview.Skipped));
    }

    public XlsxFile GetTemplate(ImportKind kind)
    {
        var fields = GetFields(kind);
        var title = kind switch
        {
            ImportKind.Categories => "Categorias",
            ImportKind.Customers => "Clientes",
            _ => "Produtos",
        };
        var textColumns = fields.Select((field, index) => (field, index)).Where(pair => TextFields.Contains(pair.field.Key)).Select(pair => pair.index);
        var sheet = new XlsxSheet(title, [.. fields.Select(field => field.Name)], textColumns);
        foreach (var example in GetExamples(kind))
        {
            sheet.Add([.. fields.Select(field => example.GetValueOrDefault(field.Key))]);
        }

        return sheet.ToFile($"Modelo de {title.ToLowerInvariant()}");
    }

    private static IEnumerable<Dictionary<string, string>> GetExamples(ImportKind kind)
    {
        switch (kind)
        {
            case ImportKind.Categories:
                yield return new() { [ImportFields.Category.Name] = "Roupas", [ImportFields.Category.IsActive] = "Sim" };
                yield return new()
                {
                    [ImportFields.Category.Name] = "Camisetas", [ImportFields.Category.Parent] = "Roupas", [ImportFields.Category.IsActive] = "Sim",
                };
                yield return new() { [ImportFields.Category.Name] = "Acessórios", [ImportFields.Category.IsActive] = "Sim" };
                break;
            case ImportKind.Customers:
                yield return new()
                {
                    [ImportFields.Customer.Kind] = "Pessoa física",
                    [ImportFields.Customer.Name] = "Maria Exemplo",
                    [ImportFields.Customer.WhatsApp] = "(85) 91234-5678",
                    [ImportFields.Customer.Email] = "maria@example.com",
                    [ImportFields.Customer.BirthDate] = "25/03/1990",
                    [ImportFields.Customer.State] = "CE",
                    [ImportFields.Customer.City] = "Fortaleza",
                    [ImportFields.Customer.District] = "Centro",
                    [ImportFields.Customer.Street] = "Rua Exemplo",
                    [ImportFields.Customer.StreetNumber] = "100",
                };
                yield return new()
                {
                    [ImportFields.Customer.Kind] = "Pessoa jurídica",
                    [ImportFields.Customer.Name] = "Loja Exemplo Ltda",
                    [ImportFields.Customer.Phone] = "(85) 3456-7890",
                };
                break;
            default:
                foreach (var (size, stock) in new[] { ("P", "10"), ("M", "8") })
                {
                    yield return new()
                    {
                        [ImportFields.Product.Name] = "Camiseta básica",
                        [ImportFields.Product.Category] = "Roupas > Camisetas",
                        [ImportFields.Product.Brand] = "Algodão Bom",
                        [ImportFields.Product.Unit] = "Peça",
                        [ImportFields.Product.Cost] = "24,50",
                        [ImportFields.Product.Price] = "59,90",
                        [ImportFields.Product.Minimum] = "3",
                        [ImportFields.Product.Size] = size,
                        [ImportFields.Product.Color] = "Preta",
                        [ImportFields.Product.Stock] = stock,
                    };
                }

                yield return new()
                {
                    [ImportFields.Product.Name] = "Cinto de couro",
                    [ImportFields.Product.Category] = "Acessórios",
                    [ImportFields.Product.Unit] = "Unidade",
                    [ImportFields.Product.Cost] = "61,00",
                    [ImportFields.Product.Price] = "129,00",
                    [ImportFields.Product.Stock] = "5",
                };
                break;
        }
    }

    /// <summary>Permissões e associação de colunas, antes de olhar os dados.</summary>
    private async Task<OperationResult> CheckAsync(ImportRequest request, CancellationToken cancellationToken)
    {
        foreach (var right in new[] { AccessRight.ExchangeData, GetRight(request.Kind) })
        {
            if (await access.DemandAsync(right, cancellationToken) is { Succeeded: false } denied)
            {
                return denied;
            }
        }

        var fields = GetFields(request.Kind);
        var issues = new List<ValidationIssue>();
        foreach (var group in request.Columns.Where(pair => fields.Any(field => field.Key == pair.Key)).GroupBy(pair => pair.Value))
        {
            if (group.Key < 0 || group.Key >= request.Table.Headers.Count)
            {
                issues.Add(ValidationIssue.Error("import.columns.missing", "A associação aponta para uma coluna que não existe na planilha."));
            }
            else if (group.Count() > 1)
            {
                var names = string.Join(" e ", group.Select(pair => $"\"{fields.First(field => field.Key == pair.Key).Name}\""));
                issues.Add(ValidationIssue.Error("import.columns.repeated", $"A coluna \"{request.Table.Headers[group.Key]}\" está associada a {names}. Escolha uma só."));
            }
        }

        string[] keys = request.Kind switch
        {
            ImportKind.Categories => [ImportFields.Category.Name],
            ImportKind.Customers => [ImportFields.Customer.Name, ImportFields.Customer.Document],
            _ => [ImportFields.Product.Name, ImportFields.Product.Id, ImportFields.Product.Code, ImportFields.Product.VariationCode, ImportFields.Product.Barcode],
        };
        if (!keys.Any(request.Columns.ContainsKey))
        {
            var names = string.Join(" ou ", keys.Select(key => $"\"{fields.First(field => field.Key == key).Name}\""));
            issues.Add(ValidationIssue.Error("import.columns.key", $"Associe pelo menos a coluna {names}, para reconhecer cada linha."));
        }

        return issues.Count == 0 ? OperationResult.Success : OperationResult.Failure(issues);
    }

    private async Task<(ImportPreview Preview, ImportBatch Batch)> PlanAsync(ImportRequest request, CancellationToken cancellationToken)
    {
        var fields = GetFields(request.Kind);
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var context = new ImportSettings(
            today, clock.GetUtcNow().UtcDateTime, access.RecordName(StockMovement.UserMaxLength), settings.Current.Store.GeneratesBarcodes);
        var plan = request.Kind switch
        {
            ImportKind.Categories => new CategoryImportPlanner(request, fields, context, await categories.GetAllAsync(cancellationToken)).Plan(),
            ImportKind.Customers => new CustomerImportPlanner(
                request, fields, context, (await customers.SearchAsync(null, PageRequest.All, cancellationToken)).Items).Plan(),
            _ => new ProductImportPlanner(
                request,
                fields,
                context,
                (await catalog.SearchAsync(new CatalogFilter(), PageRequest.All, cancellationToken)).Items,
                await categories.GetAllAsync(cancellationToken)).Plan(),
        };
        var signature = string.Join(
            '\n',
            plan.Rows.Select(row => $"{row.Line}|{row.Action}|{row.Item}|{row.Details}|{string.Join('|', row.Issues.Select(issue => issue.Message))}")
                .Prepend($"{request.Kind}|{request.Mode}"));
        return (new ImportPreview(request.Kind, request.Mode, plan.Rows) { Signature = signature }, plan.Batch);
    }
}
