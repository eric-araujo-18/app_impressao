using LabelStudio.Application.Exchange;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.DTOs;

/// <summary>O que uma planilha importa.</summary>
public enum ImportKind
{
    Products = 1,
    Categories = 2,
    Customers = 3,
}

/// <summary>O que fazer com o que já está cadastrado.</summary>
public enum ImportMode
{
    /// <summary>Inclui o que é novo e atualiza o que já existe.</summary>
    AddAndUpdate = 0,

    /// <summary>Só inclui o que é novo; o que já existe fica como está.</summary>
    AddOnly = 1,

    /// <summary>Só atualiza o que já existe; nada é incluído.</summary>
    UpdateOnly = 2,
}

/// <summary>O que a importação faz com uma linha.</summary>
public enum ImportAction
{
    Add = 1,
    Update = 2,
    Unchanged = 3,
    Skip = 4,
    Error = 5,
}

/// <summary>O que pode ser exportado.</summary>
public enum ExportKind
{
    Products = 1,
    Categories = 2,
    Customers = 3,
    Stock = 4,
    Movements = 5,
    Sales = 6,
    SaleItems = 7,
    Payments = 8,
    Suppliers = 9,
    Receivables = 10,
    Receipts = 11,
    CashSessions = 12,
    CashEntries = 13,
    Payables = 14,
    PayablePayments = 15,
    Purchases = 16,
}

/// <summary>Coluna que a importação entende.</summary>
/// <param name="Key">Identificador estável, usado na associação de colunas.</param>
/// <param name="Name">Nome mostrado e usado como cabeçalho nos modelos e nas exportações.</param>
/// <param name="Hint">O que vai na coluna.</param>
/// <param name="Synonyms">Outros cabeçalhos reconhecidos, já simplificados.</param>
public sealed record ImportField(string Key, string Name, string Hint, IReadOnlyList<string> Synonyms)
{
    /// <summary>Custos só aparecem para quem pode vê-los.</summary>
    public bool IsCost { get; init; }

    public override string ToString() => Name;
}

/// <summary>Planilha, associação de colunas e modo escolhidos.</summary>
/// <param name="Kind">O que a planilha importa.</param>
/// <param name="Table">Planilha lida.</param>
/// <param name="Columns">Coluna da planilha para cada campo, pelo <see cref="ImportField.Key"/>; os campos ausentes não são importados.</param>
/// <param name="Mode">O que fazer com o que já existe.</param>
public sealed record ImportRequest(ImportKind Kind, CsvTable Table, IReadOnlyDictionary<string, int> Columns, ImportMode Mode);

/// <summary>O que acontece com uma linha.</summary>
/// <param name="Line">Linha do arquivo.</param>
/// <param name="Item">O que a linha descreve, como "Camiseta básica · P · Preta".</param>
/// <param name="Action">O que será feito.</param>
/// <param name="Details">As mudanças campo a campo, ou o motivo de nada mudar.</param>
/// <param name="Issues">Erros, que impedem a importação, e avisos.</param>
public sealed record ImportRow(int Line, string Item, ImportAction Action, string Details, IReadOnlyList<ValidationIssue> Issues)
{
    public bool HasErrors => Action == ImportAction.Error;

    public bool HasWarnings => Issues.Any(issue => issue.Severity == IssueSeverity.Warning);

    public override string ToString() => $"Linha {Line}: {Item}";
}

/// <summary>Prévia da importação: nada é gravado antes da confirmação.</summary>
public sealed record ImportPreview(ImportKind Kind, ImportMode Mode, IReadOnlyList<ImportRow> Rows)
{
    public int Added => Count(ImportAction.Add);

    public int Updated => Count(ImportAction.Update);

    public int Unchanged => Count(ImportAction.Unchanged);

    public int Skipped => Count(ImportAction.Skip);

    public int Errors => Count(ImportAction.Error);

    public int Warnings => Rows.Count(row => row.HasWarnings);

    /// <summary>Sem erros e com algo a incluir ou atualizar.</summary>
    public bool CanImport => Errors == 0 && Added + Updated > 0;

    /// <summary>Resumo de tudo o que a prévia mostrou, para conferir que nada mudou até a confirmação.</summary>
    public string Signature { get; init; } = string.Empty;

    private int Count(ImportAction action) => Rows.Count(row => row.Action == action);
}

/// <summary>Resultado da importação gravada.</summary>
public sealed record ImportSummary(int Added, int Updated, int Unchanged, int Skipped);

/// <summary>Categoria nova ou alterada por uma importação.</summary>
/// <param name="Key">Identifica a categoria dentro do lote.</param>
/// <param name="Category">Categoria; sem identificador quando é nova.</param>
/// <param name="ParentKey">Categoria principal nova do mesmo lote; nula quando ela já existe ou não há.</param>
public sealed record CategoryImport(string Key, Category Category, string? ParentKey = null);

/// <summary>Produto incluído ou alterado por uma importação.</summary>
/// <param name="Save">Produto, saldo inicial e regras de gravação.</param>
/// <param name="CategoryKey">Categoria nova do mesmo lote; nula quando o produto já tem o identificador dela.</param>
public sealed record FamilyImport(CatalogSave Save, string? CategoryKey = null);

/// <summary>Tudo o que uma importação grava, em uma única transação.</summary>
public sealed record ImportBatch
{
    /// <summary>Categorias, as principais antes das subcategorias.</summary>
    public IReadOnlyList<CategoryImport> Categories { get; init; } = [];

    public IReadOnlyList<FamilyImport> Families { get; init; } = [];

    public IReadOnlyList<Customer> Customers { get; init; } = [];

    public bool IsEmpty => Categories.Count == 0 && Families.Count == 0 && Customers.Count == 0;
}
