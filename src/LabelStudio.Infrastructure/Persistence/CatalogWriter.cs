using LabelStudio.Application.DTOs;
using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Enums;
using LabelStudio.Domain.Validators;
using LabelStudio.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Persistence;

/// <summary>
/// Grava um produto com as suas variações dentro de uma transação já aberta: confere a exclusividade dos códigos, numera os que faltam e
/// lança o saldo inicial. O que recebe não é alterado, para que uma gravação recusada não deixe códigos pela metade na tela.
/// </summary>
internal sealed class CatalogWriter(LabelStudioDbContext context)
{
    private const int VariationNumberLength = 3;

    /// <summary>Código de outro produto que coincide com um dos que estão sendo gravados.</summary>
    private sealed record CodeInUse(string Code, string Barcode, string Owner);

    public async Task<CatalogSaveResult> WriteAsync(CatalogSave save, CancellationToken cancellationToken)
    {
        var family = save.Family.Clone();
        family.Category = null;
        context.ChangeTracker.Clear();
        var stored = family.Id == 0 ? null : await LoadAsync(family.Id, cancellationToken);
        if (CheckVersion(family, stored) is { } outdated)
        {
            return Refuse([outdated]);
        }

        var before = stored?.Variations.ToDictionary(variation => variation.Id) ?? [];
        var issues = await RemoveMissingAsync(family, before, cancellationToken);
        if (issues.Count == 0)
        {
            issues = await CheckCodesAsync(family, stored, before, cancellationToken);
        }

        if (issues.Count > 0)
        {
            return Refuse(issues);
        }

        await FillCodesAsync(family, save, cancellationToken);
        await ReleaseChangedCodesAsync(family, before, cancellationToken);
        var replacedPicture = await SavePictureAsync(family, stored, save.Picture, save.SavedAtUtc, cancellationToken);
        await SaveFamilyAsync(family, stored, save.SavedAtUtc, cancellationToken);
        if (replacedPicture is { } picture)
        {
            await context.Pictures.Where(candidate => candidate.Id == picture).ExecuteDeleteAsync(cancellationToken);
        }

        issues = await AddOpeningStockAsync(family, before, save, cancellationToken);
        if (issues.Count > 0)
        {
            return Refuse(issues);
        }

        await ClearSolvedRepetitionsAsync(context, cancellationToken);
        context.ChangeTracker.Clear();
        return new CatalogSaveResult(family.Id, []);
    }

    /// <summary>Repetições da versão 1.0.0 que deixaram de existir voltam a ser códigos exclusivos como os outros.</summary>
    public static Task ClearSolvedRepetitionsAsync(LabelStudioDbContext context, CancellationToken cancellationToken) =>
        context.Products
            .Where(product => product.HasRepeatedCodes && !context.Products.Any(other => other.Id != product.Id
                && ((product.Code != string.Empty && other.Code == product.Code)
                    || (product.Barcode != string.Empty && other.Barcode == product.Barcode))))
            .ExecuteUpdateAsync(update => update.SetProperty(product => product.HasRepeatedCodes, false), cancellationToken);

    private static CatalogSaveResult Refuse(IReadOnlyList<ValidationIssue> issues) => new(0, issues);

    private static bool IsSame(string first, string second) => string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

    private static ValidationIssue? CheckVersion(ProductFamily family, ProductFamily? stored)
    {
        if (family.Id != 0 && stored is null)
        {
            return ValidationIssue.Error("product.missing", "Este produto não existe mais.");
        }

        return stored is not null && stored.Version != family.Version
            ? ValidationIssue.Error(
                "product.changed",
                "Este produto foi alterado em outra janela ou no outro programa. Feche e abra de novo para ver os dados atuais.")
            : null;
    }

    private Task<ProductFamily?> LoadAsync(int id, CancellationToken cancellationToken) =>
        context.ProductFamilies
            .AsNoTracking()
            .Include(family => family.Variations)
            .FirstOrDefaultAsync(family => family.Id == id, cancellationToken);

    /// <summary>Apaga as variações retiradas do produto, desde que nenhuma venda ou movimentação as cite.</summary>
    private async Task<List<ValidationIssue>> RemoveMissingAsync(
        ProductFamily family, Dictionary<int, Product> before, CancellationToken cancellationToken)
    {
        var kept = family.Variations.Select(variation => variation.Id).ToHashSet();
        var removed = before.Keys.Where(id => !kept.Contains(id)).ToList();
        if (removed.Count == 0)
        {
            return [];
        }

        var withHistory = await CatalogHistory.FindAsync(context, removed, cancellationToken);
        if (withHistory.Count > 0)
        {
            var names = string.Join(", ", withHistory.Select(id => before[id].VariationName));
            return
            [
                ValidationIssue.Error(
                    "product.variations.history",
                    $"Há vendas ou movimentações de estoque destas variações, por isso elas não podem ser excluídas: {names}. Desative-as."),
            ];
        }

        await context.Products.Where(product => removed.Contains(product.Id)).ExecuteDeleteAsync(cancellationToken);
        return [];
    }

    /// <summary>
    /// Confere só o que mudou. Um código repetido que veio da versão 1.0.0 não impede alterar o restante do produto, mas continua
    /// sinalizado.
    /// </summary>
    private async Task<List<ValidationIssue>> CheckCodesAsync(
        ProductFamily family, ProductFamily? stored, Dictionary<int, Product> before, CancellationToken cancellationToken)
    {
        var others = await FindOthersAsync(family, cancellationToken);
        var issues = new List<ValidationIssue>();
        foreach (var variation in family.Variations)
        {
            var old = before.GetValueOrDefault(variation.Id);
            var sameCode = others.Find(other => variation.Code.Length > 0 && IsSame(other.Code, variation.Code));
            var sameBarcode = others.Find(other => variation.Barcode.Length > 0 && IsSame(other.Barcode, variation.Barcode));
            if (old is null || !IsSame(old.Code, variation.Code))
            {
                AddCodeInUse(issues, variation.Code, sameCode);
            }

            if (variation.Barcode.Length > 0 && (old is null || !IsSame(old.Barcode, variation.Barcode)))
            {
                if (sameBarcode is not null)
                {
                    issues.Add(ValidationIssue.Error(
                        "product.barcode.duplicate", $"O código de barras {variation.Barcode} já é usado por \"{sameBarcode.Owner}\"."));
                }
                else if (ProductFamilyValidator.ValidateBarcode(variation.Barcode) is { } issue)
                {
                    issues.Add(issue);
                }
            }

            variation.HasRepeatedCodes = old is { HasRepeatedCodes: true } && (sameCode is not null || sameBarcode is not null);
        }

        if (family.HasGrid && family.Code.Length > 0 && (stored is null || !IsSame(stored.Code, family.Code)))
        {
            AddCodeInUse(issues, family.Code, others.Find(other => IsSame(other.Code, family.Code)));
        }

        return issues;
    }

    private static void AddCodeInUse(List<ValidationIssue> issues, string code, CodeInUse? other)
    {
        if (other is not null)
        {
            issues.Add(ValidationIssue.Error("product.code.duplicate", $"O código {code} já é usado por \"{other.Owner}\"."));
        }
    }

    private async Task<List<CodeInUse>> FindOthersAsync(ProductFamily family, CancellationToken cancellationToken)
    {
        var codes = family.Variations.Select(variation => variation.Code).Append(family.Code).Where(code => code.Length > 0).Distinct().ToList();
        var barcodes = family.Variations.Select(variation => variation.Barcode).Where(barcode => barcode.Length > 0).Distinct().ToList();
        var products = await context.Products
            .AsNoTracking()
            .Where(product => product.FamilyId != family.Id && (codes.Contains(product.Code) || barcodes.Contains(product.Barcode)))
            .ToListAsync(cancellationToken);
        var families = await context.ProductFamilies
            .AsNoTracking()
            .Where(other => other.Id != family.Id && codes.Contains(other.Code))
            .Select(other => new CodeInUse(other.Code, string.Empty, other.Name))
            .ToListAsync(cancellationToken);
        return [.. products.Select(product => new CodeInUse(product.Code, product.Barcode, product.FullName)), .. families];
    }

    private async Task FillCodesAsync(ProductFamily family, CatalogSave save, CancellationToken cancellationToken)
    {
        // Com uma única variação, o código dela e o do produto são o mesmo.
        var only = family.Variations is [var single] ? single : null;
        if (only is not null && (!family.HasGrid || family.Code.Length == 0))
        {
            family.Code = only.Code;
        }

        if (save.GeneratesCodes && family.Code.Length == 0)
        {
            family.Code = await NumberSequences.NextProductCodeAsync(context, cancellationToken);
        }

        foreach (var variation in family.Variations)
        {
            if (save.GeneratesCodes && variation.Code.Length == 0)
            {
                variation.Code = only is null ? await NextVariationCodeAsync(family, cancellationToken) : family.Code;
            }

            if (save.GeneratesBarcodes && variation.Barcode.Length == 0)
            {
                variation.Barcode = await NumberSequences.NextBarcodeAsync(context, cancellationToken);
            }
        }
    }

    /// <summary>Código do produto seguido de um número, como "PRD-000001-02".</summary>
    private async Task<string> NextVariationCodeAsync(ProductFamily family, CancellationToken cancellationToken)
    {
        var prefix = family.Code + "-";
        if (prefix.Length + VariationNumberLength > Product.CodeMaxLength)
        {
            return await NumberSequences.NextProductCodeAsync(context, cancellationToken);
        }

        var last = family.Variations
            .Where(variation => variation.Code.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(variation => int.TryParse(variation.Code.AsSpan(prefix.Length), out var number) ? number : 0)
            .DefaultIfEmpty()
            .Max();
        while (true)
        {
            var code = prefix + (++last).ToString("00", null);
            if (!await NumberSequences.IsCodeUsedAsync(context, code, cancellationToken))
            {
                return code;
            }
        }
    }

    /// <summary>
    /// Solta os códigos que vão mudar de dono dentro do mesmo produto: ao trocar os de duas variações entre si, a primeira gravação
    /// esbarraria na segunda.
    /// </summary>
    private async Task ReleaseChangedCodesAsync(ProductFamily family, Dictionary<int, Product> before, CancellationToken cancellationToken)
    {
        var changed = family.Variations
            .Where(variation => before.TryGetValue(variation.Id, out var old)
                && (!IsSame(old.Code, variation.Code) || !IsSame(old.Barcode, variation.Barcode)))
            .Select(variation => variation.Id)
            .ToList();
        if (changed.Count > 0)
        {
            await context.Products
                .Where(product => changed.Contains(product.Id))
                .ExecuteUpdateAsync(
                    update => update.SetProperty(product => product.Code, string.Empty).SetProperty(product => product.Barcode, string.Empty),
                    cancellationToken);
        }
    }

    /// <returns>Foto que deixou de ser usada.</returns>
    private async Task<int?> SavePictureAsync(
        ProductFamily family, ProductFamily? stored, byte[]? content, DateTime now, CancellationToken cancellationToken)
    {
        family.PictureId = stored?.PictureId;
        if (content is null)
        {
            return null;
        }

        family.PictureId = null;
        if (content.Length > 0)
        {
            var picture = new Picture { Content = content, CreatedAtUtc = now };
            context.Add(picture);
            await context.SaveChangesAsync(cancellationToken);
            context.ChangeTracker.Clear();
            family.PictureId = picture.Id;
        }

        return stored?.PictureId;
    }

    private async Task SaveFamilyAsync(ProductFamily family, ProductFamily? stored, DateTime now, CancellationToken cancellationToken)
    {
        family.CreatedAtUtc = stored?.CreatedAtUtc ?? now;
        family.UpdatedAtUtc = now;
        family.Version = (stored?.Version ?? 0) + 1;
        foreach (var variation in family.Variations)
        {
            variation.CreatedAtUtc = variation.Id == 0 ? now : variation.CreatedAtUtc;
            variation.UpdatedAtUtc = now;
        }

        // O fornecedor digitado é ligado ao cadastro, que é criado na hora quando ainda não existe.
        (family.SupplierId, family.Supplier) = await SupplierLinks.ResolveAsync(context, family.Supplier, now, cancellationToken);

        // O grafo inteiro é gravado: o que tem identificador é atualizado e o que não tem é incluído.
        context.Update(family);
        if (stored is not null)
        {
            context.Entry(family).Property(entity => entity.Version).OriginalValue = stored.Version;
        }

        SetSearchText(family);
        await context.SaveChangesAsync(cancellationToken);
        context.ChangeTracker.Clear();
    }

    private void SetSearchText(ProductFamily family)
    {
        List<string> fields = [family.Name, family.Code, family.Brand];
        foreach (var variation in family.Variations)
        {
            context.SetSearchText(
                variation, variation.Name, variation.Code, variation.Barcode, variation.Size, variation.Color, family.Brand, family.Code);
            fields.AddRange([variation.Code, variation.Barcode, variation.Size, variation.Color]);
        }

        context.SetSearchText(family, [.. fields.Where(field => field.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)]);
    }

    private async Task<List<ValidationIssue>> AddOpeningStockAsync(
        ProductFamily family, Dictionary<int, Product> before, CatalogSave save, CancellationToken cancellationToken)
    {
        var isImport = save.Origin == MovementOrigin.Import;
        var movements = family.Variations
            .Where(variation => !before.ContainsKey(variation.Id) && save.OpeningStock.GetValueOrDefault(variation.PublicId) != 0)
            .Select(variation => new StockMovement
            {
                ProductId = variation.Id,
                Kind = isImport ? StockMovementKind.Import : StockMovementKind.InitialStock,
                Origin = save.Origin,
                Quantity = save.OpeningStock[variation.PublicId],
                OccurredAtUtc = save.SavedAtUtc,
                Reason = isImport ? "Importação de planilha" : "Saldo inicial do cadastro",
                Document = save.OpeningDocument,
                RegisteredBy = save.SavedBy,
            })
            .ToList();
        return movements.Count == 0 ? [] : [.. await StockLedger.ApplyAsync(context, movements, allowsNegative: false, cancellationToken)];
    }
}

/// <summary>Produtos que já aparecem em vendas ou movimentações e, por isso, não podem ser apagados.</summary>
internal static class CatalogHistory
{
    public static Task<List<int>> FindAsync(LabelStudioDbContext context, IReadOnlyCollection<int> productIds, CancellationToken cancellationToken) =>
        context.Products
            .Where(product => productIds.Contains(product.Id)
                && (context.StockMovements.Any(movement => movement.ProductId == product.Id)
                    || context.SaleItems.Any(item => item.ProductId == product.Id)))
            .Select(product => product.Id)
            .ToListAsync(cancellationToken);
}
