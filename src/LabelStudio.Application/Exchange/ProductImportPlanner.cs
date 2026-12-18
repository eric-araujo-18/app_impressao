using LabelStudio.Application.DTOs;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Services;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;
using Columns = LabelStudio.Application.Exchange.ImportFields.Product;

namespace LabelStudio.Application.Exchange;

/// <summary>
/// Prévia da importação de produtos. Cada linha é uma variação. As linhas se juntam no mesmo produto pela variação já cadastrada, pelo código
/// do produto ou pelo nome; sem tamanho nem cor, cada código é um produto. Células vazias mantêm o valor atual, e o saldo das variações já
/// cadastradas não muda: só as novas recebem estoque inicial, lançado como movimentação de importação.
/// </summary>
internal sealed class ProductImportPlanner
{
    private const string FamilyErrorsCode = "import.product.family";

    private static readonly Dictionary<string, MeasureUnit> Units = CreateUnits();

    private readonly ImportRequest _request;
    private readonly IReadOnlyList<ImportField> _fields;
    private readonly ImportSettings _settings;
    private readonly IReadOnlyList<Category> _categoryList;
    private readonly CategoryResolver _categories;
    private readonly Dictionary<Guid, Stored> _byId;
    private readonly ILookup<string, Stored> _byCode;
    private readonly ILookup<string, Stored> _byBarcode;
    private readonly ILookup<string, ProductFamily> _familiesByCode;
    private readonly ILookup<string, ProductFamily> _familiesByName;

    /// <summary>Códigos já tomados por um produto da planilha, com a linha em que apareceram.</summary>
    private readonly Dictionary<string, (int Line, ProductFamily Family)> _claimed = [];

    public ProductImportPlanner(
        ImportRequest request,
        IReadOnlyList<ImportField> fields,
        ImportSettings settings,
        IReadOnlyList<ProductFamily> families,
        IReadOnlyList<Category> categories)
    {
        _request = request;
        _fields = fields;
        _settings = settings;
        _categoryList = categories;
        _categories = new CategoryResolver(categories, settings.NowUtc);
        var stored = families.SelectMany(family => family.Variations.Select(variation => new Stored(family, variation))).ToList();
        _byId = stored.ToDictionary(item => item.Variation.PublicId);
        _byCode = stored.Where(item => item.Variation.Code.Length > 0).ToLookup(item => Key(item.Variation.Code));
        _byBarcode = stored.Where(item => item.Variation.Barcode.Length > 0).ToLookup(item => Key(item.Variation.Barcode));
        _familiesByCode = families.Where(family => family.Code.Length > 0).ToLookup(family => Key(family.Code));
        _familiesByName = families.ToLookup(family => CsvValues.Simplify(family.Name));
    }

    public ImportPlan Plan()
    {
        var lines = _request.Table.Rows.Select(Read).ToList();
        var ids = new Dictionary<Guid, int>();
        foreach (var line in lines)
        {
            if (line.PublicId is { } id && !ids.TryAdd(id, line.Number))
            {
                line.Values.Error("import.product.repeated", $"Repete o identificador da linha {ids[id]}.");
            }

            Locate(line);
        }

        var outcomes = new Dictionary<ProductLine, Outcome>();
        var written = new List<FamilyImport>();
        foreach (var group in lines.GroupBy(GroupKey))
        {
            PlanFamily([.. group], outcomes, written);
        }

        var rows = lines.Select(line => ToRow(line, outcomes[line])).ToList();
        return new ImportPlan(rows, new ImportBatch
        {
            Categories = _categories.GetCreated(written.Select(item => item.CategoryKey)),
            Families = written,
        });
    }

    /// <summary>Unidade de medida pelo nome ou pela abreviação, como "Peça", "pç", "kg" ou "m²".</summary>
    public static MeasureUnit? FindUnit(string text) => Units.TryGetValue(UnitKey(text), out var unit) ? unit : null;

    private static string Key(string code) => code.Trim().ToUpperInvariant();

    private static ImportRow ToRow(ProductLine line, Outcome outcome) => line.Values.HasErrors
        ? new ImportRow(line.Number, outcome.Item, ImportAction.Error, string.Empty, line.Values.Issues)
        : new ImportRow(line.Number, outcome.Item, outcome.Action, outcome.Details, line.Values.Issues);

    private static bool IsSameCode(string first, string second) => string.Equals(first.Trim(), second.Trim(), StringComparison.OrdinalIgnoreCase);

    private static string UnitKey(string text) => CsvValues.Simplify(text.Replace('²', '2')).Replace(" ", string.Empty, StringComparison.Ordinal);

    private static Dictionary<string, MeasureUnit> CreateUnits()
    {
        var units = new Dictionary<string, MeasureUnit>(StringComparer.Ordinal);
        foreach (var unit in Enum.GetValues<MeasureUnit>())
        {
            units[UnitKey(unit.ToDisplayName())] = unit;
            units[UnitKey(unit.ToAbbreviation())] = unit;
        }

        foreach (var (name, unit) in new[]
        {
            ("und", MeasureUnit.Unit), ("unid", MeasureUnit.Unit), ("u", MeasureUnit.Unit), ("peca", MeasureUnit.Piece), ("pecas", MeasureUnit.Piece),
            ("pares", MeasureUnit.Pair), ("pr", MeasureUnit.Pair), ("pacote", MeasureUnit.Package), ("pc", MeasureUnit.Piece),
            ("mt", MeasureUnit.Meter), ("metros", MeasureUnit.Meter), ("m2", MeasureUnit.SquareMeter), ("quilo", MeasureUnit.Kilogram),
            ("kilo", MeasureUnit.Kilogram), ("kgs", MeasureUnit.Kilogram), ("gr", MeasureUnit.Gram), ("lt", MeasureUnit.Liter),
        })
        {
            units[name] = unit;
        }

        return units;
    }

    private ProductLine Read(CsvRow row)
    {
        var values = new ImportLine(row, _request.Columns, _fields);
        return new ProductLine(values)
        {
            PublicId = ReadId(values),
            Code = values.Code(Columns.Code),
            Name = values.Text(Columns.Name),
            Category = values.Text(Columns.Category),
            Brand = values.Text(Columns.Brand),
            Manufacturer = values.Text(Columns.Manufacturer),
            Supplier = values.Text(Columns.Supplier),
            Unit = values.Choice(Columns.Unit, FindUnit, "uma unidade de medida, como Unidade, Peça, Par, Metro ou kg"),
            Description = values.Text(Columns.Description),
            Cost = values.Decimal(Columns.Cost),
            Price = values.Decimal(Columns.Price),
            PromotionalPrice = values.Decimal(Columns.PromotionalPrice),
            WholesalePrice = values.Decimal(Columns.WholesalePrice),
            WholesaleMinimum = values.Decimal(Columns.WholesaleMinimum),
            PromotionStart = values.Date(Columns.PromotionStart),
            PromotionEnd = values.Date(Columns.PromotionEnd),
            Minimum = values.Decimal(Columns.Minimum),
            Maximum = values.Decimal(Columns.Maximum),
            Location = values.Text(Columns.Location),
            Weight = values.Decimal(Columns.Weight),
            Dimensions = values.Text(Columns.Dimensions),
            Notes = values.Text(Columns.Notes),
            IsActive = values.Bool(Columns.IsActive),
            Size = values.Text(Columns.Size),
            Color = values.Text(Columns.Color),
            VariationCode = values.Code(Columns.VariationCode),
            Barcode = values.Code(Columns.Barcode),
            VariationPrice = values.Decimal(Columns.VariationPrice),
            VariationCost = values.Decimal(Columns.VariationCost),
            VariationMinimum = values.Decimal(Columns.VariationMinimum),
            VariationActive = values.Bool(Columns.VariationActive),
            Stock = values.Decimal(Columns.Stock),
        };
    }

    private static Guid? ReadId(ImportLine values)
    {
        if (values.Text(Columns.Id) is not { } text)
        {
            return null;
        }

        if (Guid.TryParse(text, out var id))
        {
            return id;
        }

        values.Error("import.value", $"\"Identificador\" está \"{text}\", que não foi criado por uma exportação. Apague-o para incluir o produto como novo.");
        return null;
    }

    /// <summary>Procura a variação pelo identificador, pelo código ou pelo código de barras; o produto, pelo código ou, sem código nenhum, pelo nome.</summary>
    private void Locate(ProductLine line)
    {
        Stored? match = null;
        if (line.PublicId is { } id && _byId.TryGetValue(id, out var byId))
        {
            match = byId;
        }

        var byCode = FindOne(_byCode, line.VariationCode, line, "O código");
        var byBarcode = FindOne(_byBarcode, line.Barcode, line, "O código de barras");
        if (byCode is not null && byBarcode is not null && byCode.Variation.Id != byBarcode.Variation.Id)
        {
            line.Values.Error(
                "import.product.codes",
                $"O código {line.VariationCode} é de \"{byCode.Variation.FullName}\", mas o código de barras {line.Barcode} é de \"{byBarcode.Variation.FullName}\".");
        }

        match ??= byCode ?? byBarcode;
        var family = line.Code is null ? null : _familiesByCode[Key(line.Code)].FirstOrDefault();
        if (match is not null)
        {
            if (family is not null && family.Id != match.Family.Id)
            {
                line.Values.Error(
                    "import.product.codes",
                    $"O código do produto {line.Code} é de \"{family.Name}\", mas a variação é de \"{match.Family.Name}\".");
            }

            (line.Family, line.Variation) = (match.Family, match.Variation);
            return;
        }

        if (family is not null)
        {
            line.Family = family;
            return;
        }

        if (line.Code is not null && _byCode[Key(line.Code)].FirstOrDefault() is { } owner)
        {
            line.Values.Error("import.product.codes", $"O código do produto {line.Code} já é usado por \"{owner.Variation.FullName}\".");
        }

        if (line is { Code: null, VariationCode: null, Barcode: null, PublicId: null, Name: { } name })
        {
            var named = _familiesByName[CsvValues.Simplify(name)].ToList();
            if (named.Count > 1)
            {
                line.Values.Error(
                    "import.product.name",
                    $"Há {named.Count} produtos chamados \"{name}\". Informe o código do produto ou da variação para saber qual atualizar.");
            }
            else if (named.Count == 1)
            {
                line.Family = named[0];
            }
        }
    }

    private static Stored? FindOne(ILookup<string, Stored> lookup, string? code, ProductLine line, string field)
    {
        if (code is null)
        {
            return null;
        }

        var found = lookup[Key(code)].ToList();
        if (found.Count > 1)
        {
            line.Values.Error(
                "import.product.repeated-code",
                $"{field} {code} está em mais de um produto cadastrado. Corrija em Produtos, no filtro \"Códigos a corrigir\", e importe de novo.");
            return null;
        }

        return found.FirstOrDefault();
    }

    /// <summary>
    /// Linhas do mesmo produto: o já cadastrado, o mesmo código de produto ou, com tamanho ou cor, o mesmo nome. Sem tamanho nem cor, cada
    /// código de variação é um produto separado.
    /// </summary>
    private static string GroupKey(ProductLine line) =>
        line.Family is { } family ? $"id:{family.Id}"
        : line.Code is { } code ? $"code:{Key(code)}"
        : line is { Size: null, Color: null } && (line.VariationCode ?? line.Barcode) is { } single ? $"single:{Key(single)}"
        : line.Name is { } name ? $"name:{CsvValues.Simplify(name)}"
        : $"line:{line.Number}";

    private void PlanFamily(List<ProductLine> lines, Dictionary<ProductLine, Outcome> outcomes, List<FamilyImport> written)
    {
        var stored = lines.Select(line => line.Family).FirstOrDefault(family => family is not null);
        var mode = _request.Mode;
        if (stored is null && mode == ImportMode.UpdateOnly)
        {
            foreach (var line in lines)
            {
                outcomes[line] = new Outcome(ImportAction.Skip, Describe(line, null), "Produto não cadastrado. No modo \"Só atualizar\", nada é incluído.");
            }

            return;
        }

        var family = stored?.Clone() ?? new ProductFamily { Variations = [] };
        var updatesFamily = stored is null || mode != ImportMode.AddOnly;
        var category = updatesFamily ? ApplyFamily(family, lines) : null;
        var planned = PlanVariations(family, lines, outcomes);
        foreach (var item in planned)
        {
            SetOwnValues(family, item);
        }

        if (updatesFamily)
        {
            UseProductCodeWhenSingle(stored, family, planned);
        }

        family.Normalize();
        family.ApplyToVariations();
        var opening = planned
            .Where(item => item.Before is null && item.Line.Stock is not null and not 0)
            .ToDictionary(item => item.Variation.PublicId, item => item.Line.Stock!.Value);
        var issues = Validate(stored, family, planned, opening);
        foreach (var item in planned)
        {
            outcomes[item.Line] = new Outcome(ImportAction.Unchanged, item.Variation.FullName, string.Empty);
        }

        if (planned.Count == 0)
        {
            return;
        }

        if (issues.HasErrors())
        {
            var first = planned[0].Line;
            first.Values.Issues.AddRange(issues);
            foreach (var item in planned.Skip(1))
            {
                item.Line.Values.Error(FamilyErrorsCode, $"O produto desta linha tem erros: veja a linha {first.Number}.");
            }

            return;
        }

        var familyChanges = new ChangeList();
        if (stored is not null && updatesFamily)
        {
            CompareFamily(stored, family, category, familyChanges);
        }

        var hasWork = false;
        for (var index = 0; index < planned.Count; index++)
        {
            var (line, variation, before) = planned[index];
            var changes = new ChangeList();
            if (index == 0)
            {
                changes.AddRange(familyChanges);
            }

            if (before is null)
            {
                outcomes[line] = new Outcome(ImportAction.Add, variation.FullName, DescribeNew(family, variation, stored, category, opening, index, changes));
                hasWork = true;
                continue;
            }

            CompareVariation(before, variation, changes);
            outcomes[line] = changes.Count > 0
                ? new Outcome(ImportAction.Update, variation.FullName, changes.ToString())
                : new Outcome(ImportAction.Unchanged, variation.FullName, "Nada muda.");
            hasWork |= changes.Count > 0;
        }

        if (!hasWork)
        {
            return;
        }

        // Gravar o produto cria os códigos que faltam também nas variações que já existiam: a prévia mostra isso.
        foreach (var (line, variation, _) in planned.Where(item => item.Before is not null))
        {
            var created = new ChangeList();
            created.Add("Código", variation.Code, variation.Code.Length == 0 ? "criado ao gravar" : variation.Code);
            created.Add("Código de barras", variation.Barcode, variation.Barcode.Length == 0 && _settings.GeneratesBarcodes ? "criado ao gravar" : variation.Barcode);
            if (created.Count > 0)
            {
                var details = outcomes[line].Action == ImportAction.Update ? $"{outcomes[line].Details}; {created}" : created.ToString();
                outcomes[line] = new Outcome(ImportAction.Update, variation.FullName, details);
            }
        }

        written.Add(new FamilyImport(
            new CatalogSave(family)
            {
                OpeningStock = opening,
                GeneratesCodes = true,
                GeneratesBarcodes = _settings.GeneratesBarcodes,
                Origin = MovementOrigin.Import,
                SavedAtUtc = _settings.NowUtc,
                SavedBy = _settings.SavedBy,
            },
            category?.Key));
    }

    /// <summary>Dados comuns do produto. Linhas do mesmo produto com valores diferentes para o mesmo campo são um erro.</summary>
    private CategoryResolver.Resolution? ApplyFamily(ProductFamily family, List<ProductLine> lines)
    {
        if (Agree(lines, line => line.Code, "Código do produto") is { } code && !IsSameCode(code, family.Code))
        {
            family.Code = code;
        }

        family.Name = Agree(lines, line => line.Name, "Nome") ?? family.Name;
        family.Brand = Agree(lines, line => line.Brand, "Marca") ?? family.Brand;
        family.Manufacturer = Agree(lines, line => line.Manufacturer, "Fabricante") ?? family.Manufacturer;
        family.Supplier = Agree(lines, line => line.Supplier, "Fornecedor") ?? family.Supplier;
        family.Description = Agree(lines, line => line.Description, "Descrição") ?? family.Description;
        family.Location = Agree(lines, line => line.Location, "Localização") ?? family.Location;
        family.Dimensions = Agree(lines, line => line.Dimensions, "Dimensões") ?? family.Dimensions;
        family.Notes = Agree(lines, line => line.Notes, "Observações") ?? family.Notes;
        family.Unit = Agree(lines, line => line.Unit, "Unidade") ?? family.Unit;
        family.Cost = Agree(lines, line => line.Cost, "Custo") ?? family.Cost;
        family.Price = Agree(lines, line => line.Price, "Preço de venda") ?? family.Price;
        family.PromotionalPrice = Agree(lines, line => line.PromotionalPrice, "Preço promocional") ?? family.PromotionalPrice;

        // Planilhas de outros sistemas trazem "R$ 0,00" quando o produto não tem atacado.
        if (Agree(lines, line => line.WholesalePrice, "Preço de atacado") is { } wholesale)
        {
            family.WholesalePrice = wholesale > 0 ? wholesale : null;
        }

        family.WholesaleMinimum = Agree(lines, line => line.WholesaleMinimum, "Quantidade para atacado") ?? family.WholesaleMinimum;
        family.PromotionStartsOn = Agree(lines, line => line.PromotionStart, "Início da promoção") ?? family.PromotionStartsOn;
        family.PromotionEndsOn = Agree(lines, line => line.PromotionEnd, "Fim da promoção") ?? family.PromotionEndsOn;
        family.MinimumStock = Agree(lines, line => line.Minimum, "Estoque mínimo") ?? family.MinimumStock;
        family.MaximumStock = Agree(lines, line => line.Maximum, "Estoque máximo") ?? family.MaximumStock;
        family.WeightKg = Agree(lines, line => line.Weight, "Peso (kg)") ?? family.WeightKg;
        family.IsActive = Agree(lines, line => line.IsActive, "Produto ativo") ?? family.IsActive;
        if (Agree(lines, line => line.Category, "Categoria") is not { } text)
        {
            return null;
        }

        var category = _categories.Resolve(text);
        if (category.Issue is { } issue)
        {
            lines.First(line => line.Category is not null).Values.Issues.Add(issue);
            return null;
        }

        family.CategoryId = category.Id;
        return category;
    }

    private List<Planned> PlanVariations(ProductFamily family, List<ProductLine> lines, Dictionary<ProductLine, Outcome> outcomes)
    {
        var planned = new List<Planned>();
        var seen = new Dictionary<Product, ProductLine>(ReferenceEqualityComparer.Instance);
        foreach (var line in lines)
        {
            var variation = line.Variation is { } found
                ? family.Variations.First(candidate => candidate.Id == found.Id)
                : family.Variations.FirstOrDefault(candidate =>
                    CsvValues.Simplify(candidate.Size) == CsvValues.Simplify(line.Size) && CsvValues.Simplify(candidate.Color) == CsvValues.Simplify(line.Color));
            outcomes[line] = new Outcome(ImportAction.Error, variation?.FullName ?? Describe(line, family), string.Empty);
            if (variation is not null && seen.TryGetValue(variation, out var previous))
            {
                line.Values.Error("import.product.repeated", $"Repete a variação da linha {previous.Number}.");
                continue;
            }

            if (variation is null && _request.Mode == ImportMode.UpdateOnly)
            {
                outcomes[line] = new Outcome(ImportAction.Skip, Describe(line, family), "Variação não cadastrada. No modo \"Só atualizar\", nada é incluído.");
                continue;
            }

            if (variation is { Id: > 0 } && _request.Mode == ImportMode.AddOnly)
            {
                seen[variation] = line;
                outcomes[line] = new Outcome(ImportAction.Skip, variation.FullName, "Já cadastrado. No modo \"Só incluir novos\", nada muda.");
                continue;
            }

            var before = variation?.Clone();
            if (variation is null)
            {
                variation = new Product { PublicId = line.PublicId ?? Guid.NewGuid() };
                family.Variations.Add(variation);
            }

            seen[variation] = line;
            variation.Size = line.Size ?? variation.Size;
            variation.Color = line.Color ?? variation.Color;
            variation.IsActive = line.VariationActive ?? variation.IsActive;
            if (line.VariationCode is { } code && !IsSameCode(code, variation.Code))
            {
                variation.Code = code;
            }

            if (line.Barcode is { } barcode && !IsSameCode(barcode, variation.Barcode))
            {
                variation.Barcode = barcode;
            }

            if (before is not null && line.Stock is { } counted && counted != before.Stock)
            {
                line.Values.Warning(
                    "import.product.stock",
                    $"O saldo não muda pela importação e continua {BrazilianFormat.Quantity(before.Stock)}. Para corrigir, faça um ajuste em Estoque.");
            }

            planned.Add(new Planned(line, variation, before));
        }

        return planned;
    }

    /// <summary>Preço, custo e mínimo próprios só quando diferentes dos do produto; iguais, a variação volta a acompanhar o produto.</summary>
    private static void SetOwnValues(ProductFamily family, Planned item)
    {
        var (line, variation, _) = item;
        if (line.VariationPrice is { } price)
        {
            (variation.HasOwnPrice, variation.Price) = (price != family.Price, price);
        }

        if (line.VariationCost is { } cost)
        {
            (variation.HasOwnCost, variation.Cost) = (cost != family.Cost, cost);
        }

        if (line.VariationMinimum is { } minimum)
        {
            (variation.HasOwnMinimumStock, variation.MinimumStock) = (minimum != family.MinimumStock, minimum);
        }

        if (!family.HasGrid && (variation.HasOwnPrice || variation.HasOwnCost || variation.HasOwnMinimumStock))
        {
            line.Values.Warning(
                "import.product.single",
                "Sem tamanho nem cor, valem o preço, o custo e o estoque mínimo do produto, e não os da variação.");
        }
    }

    /// <summary>
    /// Sem tamanho nem cor, o produto tem um código só, o da variação, e é ele que a gravação mantém. Quem preenche apenas "Código do produto"
    /// está dando esse código; os dois preenchidos e diferentes são um erro, para que nenhum deles seja deixado de lado sem aviso.
    /// </summary>
    private static void UseProductCodeWhenSingle(ProductFamily? stored, ProductFamily family, List<Planned> planned)
    {
        if (family.HasGrid || family.Variations is not [var only] || planned is not [var item] || !ReferenceEquals(item.Variation, only)
            || item.Line.Code is not { } code)
        {
            return;
        }

        if (item.Line.VariationCode is { } variationCode && !IsSameCode(code, variationCode))
        {
            item.Line.Values.Error(
                "import.product.codes",
                $"Sem tamanho nem cor, o produto tem um código só, mas a linha traz {code} em \"Código do produto\" e {variationCode} em \"Código da variação\". "
                    + "Deixe os dois iguais ou um deles em branco.");
            return;
        }

        // O código que encontrou o produto cadastrado não muda nada.
        if (!IsSameCode(code, only.Code) && (stored is null || !IsSameCode(code, stored.Code)))
        {
            only.Code = code;
        }
    }

    private List<ValidationIssue> Validate(ProductFamily? stored, ProductFamily family, List<Planned> planned, Dictionary<Guid, decimal> opening)
    {
        List<ValidationIssue> issues =
        [
            .. ProductFamilyValidator.Validate(family),
            .. opening.Values
                .SelectMany(quantity => StockMovementValidator.Validate(StockMovementKind.InitialStock, quantity, family.Unit, "Importação", string.Empty))
                .DistinctBy(issue => issue.Code),
        ];
        if (planned.Count > 0 && family.HasGrid && family.Code.Length > 0 && (stored is null || !IsSameCode(stored.Code, family.Code)))
        {
            Claim(planned[0].Line, family, family.Code, "O código", _byCode);
        }

        foreach (var (line, variation, before) in planned)
        {
            if (variation.Code.Length > 0 && (before is null || !IsSameCode(before.Code, variation.Code)))
            {
                Claim(line, family, variation.Code, "O código", _byCode);
            }

            if (variation.Barcode.Length > 0 && (before is null || !IsSameCode(before.Barcode, variation.Barcode)))
            {
                Claim(line, family, variation.Barcode, "O código de barras", _byBarcode);
                if (ProductFamilyValidator.ValidateBarcode(variation.Barcode) is { } issue)
                {
                    line.Values.Issues.Add(issue);
                }
            }
        }

        return issues;
    }

    /// <summary>Código novo ou trocado: não pode ser de outro produto cadastrado nem de outro produto da planilha.</summary>
    private void Claim(ProductLine line, ProductFamily family, string code, string field, ILookup<string, Stored> stored)
    {
        var key = $"{field}:{Key(code)}";
        var isOther = (ProductFamily owner) => family.Id == 0 || owner.Id != family.Id;
        if (stored[Key(code)].FirstOrDefault(owner => isOther(owner.Family)) is { } owner)
        {
            line.Values.Error("import.product.code-used", $"{field} {code} já é usado por \"{owner.Variation.FullName}\".");
        }
        else if (stored == _byCode && _familiesByCode[Key(code)].FirstOrDefault(isOther) is { } otherFamily)
        {
            line.Values.Error("import.product.code-used", $"{field} {code} já é usado pelo produto \"{otherFamily.Name}\".");
        }
        else if (_claimed.TryGetValue(key, out var claim) && !ReferenceEquals(claim.Family, family))
        {
            line.Values.Error("import.product.code-used", $"{field} {code} também está na linha {claim.Line}, em outro produto.");
        }
        else
        {
            _claimed[key] = (line.Number, family);
        }
    }

    private void CompareFamily(ProductFamily before, ProductFamily after, CategoryResolver.Resolution? category, ChangeList changes)
    {
        if (after.HasGrid)
        {
            changes.Add("Código do produto", before.Code, after.Code);
        }

        changes.Add("Nome", before.Name, after.Name);
        var categoryBefore = _categoryList.FirstOrDefault(candidate => candidate.Id == before.CategoryId)?.FullName ?? string.Empty;
        changes.Add("Categoria", categoryBefore, category is null ? categoryBefore : category.Key is null ? category.Path : $"{category.Path} (nova)");
        changes.Add("Marca", before.Brand, after.Brand);
        changes.Add("Fabricante", before.Manufacturer, after.Manufacturer);
        changes.Add("Fornecedor", before.Supplier, after.Supplier);
        changes.Add("Unidade", before.Unit.ToDisplayName(), after.Unit.ToDisplayName());
        changes.Add("Descrição", Shorten(before.Description), Shorten(after.Description));
        changes.Add("Custo", BrazilianFormat.Money(before.Cost), BrazilianFormat.Money(after.Cost));
        changes.Add("Preço de venda", BrazilianFormat.Money(before.Price), BrazilianFormat.Money(after.Price));
        changes.Add("Preço promocional", BrazilianFormat.Money(before.PromotionalPrice), BrazilianFormat.Money(after.PromotionalPrice));
        changes.Add("Preço de atacado", BrazilianFormat.Money(before.WholesalePrice), BrazilianFormat.Money(after.WholesalePrice));
        changes.Add("Quantidade para atacado", BrazilianFormat.Quantity(before.WholesaleMinimum), BrazilianFormat.Quantity(after.WholesaleMinimum));
        changes.Add("Início da promoção", BrazilianFormat.Date(before.PromotionStartsOn), BrazilianFormat.Date(after.PromotionStartsOn));
        changes.Add("Fim da promoção", BrazilianFormat.Date(before.PromotionEndsOn), BrazilianFormat.Date(after.PromotionEndsOn));
        changes.Add("Estoque mínimo", BrazilianFormat.Quantity(before.MinimumStock), BrazilianFormat.Quantity(after.MinimumStock));
        changes.Add("Estoque máximo", Quantity(before.MaximumStock), Quantity(after.MaximumStock));
        changes.Add("Localização", before.Location, after.Location);
        changes.Add("Peso (kg)", Quantity(before.WeightKg), Quantity(after.WeightKg));
        changes.Add("Dimensões", before.Dimensions, after.Dimensions);
        changes.Add("Observações", Shorten(before.Notes), Shorten(after.Notes));
        changes.Add("Produto ativo", CsvValues.Bool(before.IsActive), CsvValues.Bool(after.IsActive));
    }

    private static void CompareVariation(Product before, Product after, ChangeList changes)
    {
        changes.Add("Tamanho", before.Size, after.Size);
        changes.Add("Cor", before.Color, after.Color);
        changes.Add("Código", before.Code, after.Code);
        changes.Add("Código de barras", before.Barcode, after.Barcode);
        if (before.HasOwnPrice || after.HasOwnPrice)
        {
            changes.Add("Preço da variação", Own(before.HasOwnPrice, BrazilianFormat.Money(before.Price)), Own(after.HasOwnPrice, BrazilianFormat.Money(after.Price)));
        }

        if (before.HasOwnCost || after.HasOwnCost)
        {
            changes.Add("Custo da variação", Own(before.HasOwnCost, BrazilianFormat.Money(before.Cost)), Own(after.HasOwnCost, BrazilianFormat.Money(after.Cost)));
        }

        if (before.HasOwnMinimumStock || after.HasOwnMinimumStock)
        {
            changes.Add(
                "Mínimo da variação",
                Own(before.HasOwnMinimumStock, BrazilianFormat.Quantity(before.MinimumStock)),
                Own(after.HasOwnMinimumStock, BrazilianFormat.Quantity(after.MinimumStock)));
        }

        changes.Add("Variação ativa", CsvValues.Bool(before.IsActive), CsvValues.Bool(after.IsActive));
    }

    private static string DescribeNew(
        ProductFamily family,
        Product variation,
        ProductFamily? stored,
        CategoryResolver.Resolution? category,
        Dictionary<Guid, decimal> opening,
        int index,
        ChangeList familyChanges)
    {
        List<string> parts = [stored is null && index == 0 ? "Produto novo" : "Variação nova"];
        if (stored is null && index == 0 && category?.Key is not null)
        {
            parts.Add($"categoria nova \"{category.Path}\"");
        }

        if (variation.Price is { } price)
        {
            parts.Add($"preço {BrazilianFormat.Money(price)}");
        }

        if (opening.TryGetValue(variation.PublicId, out var stock))
        {
            parts.Add($"estoque inicial {BrazilianFormat.Quantity(stock)} {family.Unit.ToAbbreviation()}");
        }

        var text = string.Join(", ", parts) + ".";
        return familyChanges.Count > 0 ? $"{text} No produto: {familyChanges}" : text;
    }

    private static string Describe(ProductLine line, ProductFamily? family)
    {
        var name = line.Name ?? (family is { Name.Length: > 0 } ? family.Name : "(sem nome)");
        return string.Join(" · ", new[] { name, line.Size, line.Color }.Where(part => !string.IsNullOrEmpty(part)));
    }

    private static string Own(bool isOwn, string value) => isOwn ? value : "a do produto";

    private static string Quantity(decimal? value) => value is { } number ? BrazilianFormat.Quantity(number) : string.Empty;

    private static string Shorten(string text) => text.Length <= 40 ? text : text[..37] + "...";

    /// <summary>Valor comum às linhas do mesmo produto; o primeiro preenchido vale, e um diferente nas linhas seguintes é um erro.</summary>
    private static T? Agree<T>(List<ProductLine> lines, Func<ProductLine, T?> select, string field)
        where T : struct => (T?)Agree(lines, line => select(line), field, Equals);

    private static string? Agree(List<ProductLine> lines, Func<ProductLine, string?> select, string field) =>
        (string?)Agree(lines, select, field, (first, second) => CsvValues.Simplify((string)first) == CsvValues.Simplify((string)second));

    private static object? Agree(List<ProductLine> lines, Func<ProductLine, object?> select, string field, Func<object, object, bool> isSame)
    {
        ProductLine? first = null;
        object? value = null;
        foreach (var line in lines)
        {
            if (select(line) is not { } current)
            {
                continue;
            }

            if (first is null)
            {
                (first, value) = (line, current);
            }
            else if (!isSame(current, value!))
            {
                line.Values.Error("import.product.conflict", $"\"{field}\" está diferente da linha {first.Number}, que é do mesmo produto.");
            }
        }

        return value;
    }

    private sealed record Stored(ProductFamily Family, Product Variation);

    private sealed record Outcome(ImportAction Action, string Item, string Details);

    private sealed record Planned(ProductLine Line, Product Variation, Product? Before);

    /// <summary>Uma linha lida. Os valores nulos mantêm o que está cadastrado.</summary>
    private sealed class ProductLine(ImportLine values)
    {
        public ImportLine Values => values;

        public int Number => values.Number;

        public Guid? PublicId { get; init; }

        public string? Code { get; init; }

        public string? Name { get; init; }

        public string? Category { get; init; }

        public string? Brand { get; init; }

        public string? Manufacturer { get; init; }

        public string? Supplier { get; init; }

        public MeasureUnit? Unit { get; init; }

        public string? Description { get; init; }

        public decimal? Cost { get; init; }

        public decimal? Price { get; init; }

        public decimal? PromotionalPrice { get; init; }

        public decimal? WholesalePrice { get; init; }

        public decimal? WholesaleMinimum { get; init; }

        public DateOnly? PromotionStart { get; init; }

        public DateOnly? PromotionEnd { get; init; }

        public decimal? Minimum { get; init; }

        public decimal? Maximum { get; init; }

        public string? Location { get; init; }

        public decimal? Weight { get; init; }

        public string? Dimensions { get; init; }

        public string? Notes { get; init; }

        public bool? IsActive { get; init; }

        public string? Size { get; init; }

        public string? Color { get; init; }

        public string? VariationCode { get; init; }

        public string? Barcode { get; init; }

        public decimal? VariationPrice { get; init; }

        public decimal? VariationCost { get; init; }

        public decimal? VariationMinimum { get; init; }

        public bool? VariationActive { get; init; }

        public decimal? Stock { get; init; }

        /// <summary>Produto já cadastrado a que a linha se refere.</summary>
        public ProductFamily? Family { get; set; }

        /// <summary>Variação já cadastrada a que a linha se refere.</summary>
        public Product? Variation { get; set; }
    }
}
