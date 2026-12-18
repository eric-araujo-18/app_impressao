using LabelStudio.Application.DTOs;
using LabelStudio.Domain.Entities;
using Columns = LabelStudio.Application.Exchange.ImportFields.Category;

namespace LabelStudio.Application.Exchange;

/// <summary>
/// Prévia da importação de categorias. Cada categoria é reconhecida pelo nome e pela principal; a principal que não existe é criada junto.
/// Das já cadastradas, só a situação pode mudar: nome e posição se alteram na tela de categorias.
/// </summary>
internal sealed class CategoryImportPlanner(
    ImportRequest request, IReadOnlyList<ImportField> fields, ImportSettings settings, IReadOnlyList<Category> categories)
{
    public ImportPlan Plan()
    {
        var resolver = new CategoryResolver(categories, settings.NowUtc);
        var rows = new List<ImportRow>();
        var seen = new Dictionary<string, int>();
        var usedKeys = new List<string>();
        var updated = new List<CategoryImport>();
        foreach (var row in request.Table.Rows)
        {
            var values = new ImportLine(row, request.Columns, fields);
            var name = values.Text(Columns.Name);
            var parent = values.Text(Columns.Parent);
            var isActive = values.Bool(Columns.IsActive);
            var item = parent is null ? name ?? "(sem nome)" : $"{parent} › {name ?? "(sem nome)"}";
            if (name is null)
            {
                values.Error("import.category.name", "Informe o nome da categoria.");
            }
            else if (!seen.TryAdd($"{CsvValues.Simplify(parent)}>{CsvValues.Simplify(name)}", row.Line))
            {
                values.Error("import.category.repeated", $"Repete a categoria da linha {seen[$"{CsvValues.Simplify(parent)}>{CsvValues.Simplify(name)}"]}.");
            }

            var resolution = name is null || values.HasErrors ? null : resolver.ResolveExact(parent, name);
            if (resolution?.Issue is { } issue)
            {
                values.Issues.Add(issue);
            }

            if (values.HasErrors || resolution is null)
            {
                rows.Add(new ImportRow(row.Line, item, ImportAction.Error, string.Empty, values.Issues));
                continue;
            }

            rows.Add(resolution.Id is { } id
                ? PlanExisting(categories.First(category => category.Id == id), isActive, values, updated)
                : PlanNew(resolver, resolution, isActive, values, usedKeys));
        }

        return new ImportPlan(rows, new ImportBatch { Categories = [.. resolver.GetCreated(usedKeys), .. updated] });
    }

    private ImportRow PlanExisting(Category stored, bool? isActive, ImportLine values, List<CategoryImport> updated)
    {
        if (request.Mode == ImportMode.AddOnly)
        {
            return new ImportRow(values.Number, stored.FullName, ImportAction.Skip, "Já cadastrada. No modo \"Só incluir novos\", nada muda.", values.Issues);
        }

        if (isActive is not { } active || active == stored.IsActive)
        {
            return new ImportRow(values.Number, stored.FullName, ImportAction.Unchanged, "Nada muda.", values.Issues);
        }

        var category = new Category
        {
            Id = stored.Id,
            PublicId = stored.PublicId,
            Name = stored.Name,
            ParentId = stored.ParentId,
            IsActive = active,
            CreatedAtUtc = stored.CreatedAtUtc,
            UpdatedAtUtc = settings.NowUtc,
        };
        updated.Add(new CategoryImport($"#{stored.Id}", category));
        var changes = new ChangeList();
        changes.Add("Ativa", CsvValues.Bool(stored.IsActive), CsvValues.Bool(active));
        return new ImportRow(values.Number, stored.FullName, ImportAction.Update, changes.ToString(), values.Issues);
    }

    private ImportRow PlanNew(CategoryResolver resolver, CategoryResolver.Resolution resolution, bool? isActive, ImportLine values, List<string> usedKeys)
    {
        if (request.Mode == ImportMode.UpdateOnly)
        {
            return new ImportRow(values.Number, resolution.Path, ImportAction.Skip, "Categoria não cadastrada. No modo \"Só atualizar\", nada é incluído.", values.Issues);
        }

        var key = resolution.Key!;
        usedKeys.Add(key);
        resolver.GetNew(key).IsActive = isActive ?? true;
        var details = resolver.HasNewParent(key) ? "Categoria nova, com a principal também nova." : "Categoria nova.";
        return new ImportRow(values.Number, resolution.Path, ImportAction.Add, details, values.Issues);
    }
}
