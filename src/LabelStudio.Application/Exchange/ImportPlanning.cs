using LabelStudio.Application.DTOs;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;

namespace LabelStudio.Application.Exchange;

/// <summary>Dados comuns a todas as linhas de uma importação.</summary>
/// <param name="Today">Dia local, para conferir datas.</param>
/// <param name="NowUtc">Momento da gravação.</param>
/// <param name="SavedBy">Quem importou, para o histórico de estoque.</param>
/// <param name="GeneratesBarcodes">Se a loja cria código de barras interno para quem não tem.</param>
internal sealed record ImportSettings(DateOnly Today, DateTime NowUtc, string SavedBy, bool GeneratesBarcodes);

/// <summary>O que cada linha mostra na prévia e o que será gravado se ela for confirmada.</summary>
internal sealed record ImportPlan(IReadOnlyList<ImportRow> Rows, ImportBatch Batch);

/// <summary>Valores de uma linha conforme a associação de colunas. O que não pode ser lido vira um erro da linha.</summary>
internal sealed class ImportLine(CsvRow row, IReadOnlyDictionary<string, int> columns, IReadOnlyList<ImportField> fields)
{
    public int Number => row.Line;

    public List<ValidationIssue> Issues { get; } = [];

    public bool HasErrors => Issues.HasErrors();

    /// <summary>Texto da coluna; nulo quando ela não foi associada ou está em branco, o que mantém o valor atual.</summary>
    public string? Text(string key) =>
        columns.TryGetValue(key, out var column) && fields.Any(field => field.Key == key) && row[column] is { Length: > 0 } value ? value : null;

    /// <summary>Código que não pode ter passado pelo Excel como número, o que corta algarismos.</summary>
    public string? Code(string key)
    {
        var text = Text(key);
        if (text is null || !CsvValues.IsScientific(text))
        {
            return text;
        }

        Issues.Add(ValidationIssue.Error(
            "import.value.scientific",
            $"\"{NameOf(key)}\" está como \"{text}\": o Excel tratou o código como número e cortou algarismos. Formate a coluna como texto e digite de novo."));
        return null;
    }

    public decimal? Decimal(string key) => Parse<decimal>(key, CsvValues.TryParseDecimal, "um número, como 59,90");

    public DateOnly? Date(string key) => Parse<DateOnly>(key, CsvValues.TryParseDate, "uma data, como 25/12/2026");

    public bool? Bool(string key) => Parse<bool>(key, CsvValues.TryParseBool, "Sim ou Não");

    /// <summary>Valor de uma lista fechada, como a unidade de medida.</summary>
    public T? Choice<T>(string key, Func<string, T?> find, string expected)
        where T : struct
    {
        if (Text(key) is not { } text)
        {
            return null;
        }

        if (find(text) is { } value)
        {
            return value;
        }

        Invalid(key, text, expected);
        return null;
    }

    public void Error(string code, string message) => Issues.Add(ValidationIssue.Error(code, message));

    public void Warning(string code, string message) => Issues.Add(ValidationIssue.Warning(code, message));

    private T? Parse<T>(string key, TryParse<T> parse, string expected)
        where T : struct
    {
        if (Text(key) is not { } text)
        {
            return null;
        }

        if (parse(text, out var value))
        {
            return value;
        }

        Invalid(key, text, expected);
        return null;
    }

    private void Invalid(string key, string text, string expected) =>
        Error("import.value", $"\"{NameOf(key)}\" deveria ser {expected}, mas está \"{text}\".");

    private string NameOf(string key) => fields.First(field => field.Key == key).Name;

    private delegate bool TryParse<T>(string? text, out T value);
}

/// <summary>Mudanças campo a campo, como "Preço de venda: R$ 59,90 → R$ 64,90".</summary>
internal sealed class ChangeList
{
    private readonly List<string> _changes = [];

    public int Count => _changes.Count;

    public void Add(string field, string before, string after)
    {
        if (!string.Equals(before, after, StringComparison.Ordinal))
        {
            _changes.Add($"{field}: {Show(before)} → {Show(after)}");
        }
    }

    public void AddRange(ChangeList other) => _changes.AddRange(other._changes);

    public override string ToString() => string.Join("; ", _changes);

    private static string Show(string value) => value.Length == 0 ? "(vazio)" : value;
}

/// <summary>Encontra categorias pelo nome e prepara as que faltam, sem repetir as do mesmo lote.</summary>
internal sealed class CategoryResolver(IReadOnlyList<Category> existing, DateTime nowUtc)
{
    private readonly Dictionary<string, CategoryImport> _created = [];

    /// <param name="Id">Categoria já cadastrada.</param>
    /// <param name="Key">Categoria nova do lote.</param>
    /// <param name="Path">Nome completo, como "Roupas › Camisetas".</param>
    /// <param name="Issue">Por que não foi possível usar o texto.</param>
    public sealed record Resolution(int? Id, string? Key, string Path, ValidationIssue? Issue = null);

    /// <summary>Lê "Roupas" ou "Roupas > Camisetas". Um nome só pode ser de uma categoria principal ou de uma única subcategoria.</summary>
    public Resolution Resolve(string text)
    {
        var parts = text.Split(['>', '›'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is 0 or > 2)
        {
            return Refuse("import.category.levels", "A categoria tem no máximo dois níveis, como \"Roupas > Camisetas\".");
        }

        if (parts.Length == 1)
        {
            if (FindMain(parts[0]) is { } main)
            {
                return new Resolution(main.Id, null, main.FullName);
            }

            var children = existing.Where(category => category.ParentId is not null && IsSame(category.Name, parts[0])).ToList();
            return children switch
            {
                [var only] => new Resolution(only.Id, null, only.FullName),
                [var first, ..] => Refuse(
                    "import.category.ambiguous",
                    $"Há mais de uma subcategoria \"{first.Name}\". Informe também a principal, como \"{first.Parent?.Name} > {first.Name}\"."),
                _ => Create(parts[0], null, null),
            };
        }

        return ResolveExact(parts[0], parts[1]);
    }

    /// <summary>Categoria principal, quando <paramref name="parent"/> é nulo, ou subcategoria; o que não existe é preparado para criar.</summary>
    public Resolution ResolveExact(string? parent, string name)
    {
        if (parent is null)
        {
            return FindMain(name) is { } main ? new Resolution(main.Id, null, main.FullName) : Create(name, null, null);
        }

        if (FindMain(parent) is { } stored)
        {
            return existing.FirstOrDefault(category => category.ParentId == stored.Id && IsSame(category.Name, name)) is { } child
                ? new Resolution(child.Id, null, child.FullName)
                : Create(name, stored, null);
        }

        var created = Create(parent, null, null);
        return created.Issue is null ? Create(name, null, created) : created;
    }

    /// <summary>Categoria nova do lote, para ajustar antes de gravar.</summary>
    public Category GetNew(string key) => _created[key].Category;

    /// <summary>Verdadeiro quando a categoria principal da nova também é nova.</summary>
    public bool HasNewParent(string key) => _created[key].ParentKey is not null;

    /// <summary>Categorias novas usadas pelo que será gravado, as principais antes das subcategorias.</summary>
    public IReadOnlyList<CategoryImport> GetCreated(IEnumerable<string?> usedKeys)
    {
        var used = usedKeys.OfType<string>().ToHashSet();
        foreach (var key in used.ToList())
        {
            if (_created.TryGetValue(key, out var category) && category.ParentKey is { } parentKey)
            {
                used.Add(parentKey);
            }
        }

        return [.. _created.Values.Where(category => used.Contains(category.Key)).OrderBy(category => category.ParentKey is not null)];
    }

    public Category? FindMain(string name) =>
        existing.FirstOrDefault(category => category.ParentId is null && IsSame(category.Name, name));

    private static bool IsSame(string first, string second) => CsvValues.Simplify(first) == CsvValues.Simplify(second);

    private static Resolution Refuse(string code, string message) => new(null, null, string.Empty, ValidationIssue.Error(code, message));

    private Resolution Create(string name, Category? parent, Resolution? newParent)
    {
        var parentKey = parent is not null ? $"#{parent.Id}" : newParent?.Key;
        var key = $"{parentKey}/{CsvValues.Simplify(name)}";
        var path = parent is not null ? $"{parent.Name} › {name}" : newParent is not null ? $"{newParent.Path} › {name}" : name;
        if (_created.TryGetValue(key, out var known))
        {
            return new Resolution(null, known.Key, path);
        }

        var category = new Category { Name = name, ParentId = parent?.Id, CreatedAtUtc = nowUtc, UpdatedAtUtc = nowUtc };
        category.Normalize();
        if (CategoryValidator.Validate(category).FirstOrDefault(issue => issue.Severity == IssueSeverity.Error) is { } issue)
        {
            return new Resolution(null, null, string.Empty, issue with { Message = $"Categoria \"{name}\": {issue.Message}" });
        }

        _created[key] = new CategoryImport(key, category, newParent?.Key);
        return new Resolution(null, key, path);
    }
}
