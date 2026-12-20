using LabelStudio.Domain.Entities;
using LabelStudio.Domain.Services;
using LabelStudio.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Persistence;

/// <summary>
/// Liga o fornecedor digitado num produto ao cadastro de fornecedores. O nome é achado sem diferenciar acentos nem maiúsculas, e um nome
/// novo vira um cadastro com só o nome, que a loja completa quando quiser.
/// </summary>
internal static class SupplierLinks
{
    /// <summary>Acha o fornecedor pelo nome, cadastrando-o quando ainda não existe. Roda dentro de uma transação já aberta.</summary>
    /// <returns>O identificador e o nome como está no cadastro; vazios quando o nome está em branco.</returns>
    public static async Task<(int? Id, string Name)> ResolveAsync(
        LabelStudioDbContext context, string name, DateTime now, CancellationToken cancellationToken)
    {
        var text = TextCleaner.Line(name);
        if (text.Length == 0)
        {
            return (null, string.Empty);
        }

        if (text.Length > Supplier.NameMaxLength)
        {
            text = text[..Supplier.NameMaxLength].TrimEnd();
        }

        if (await FindAsync(context, text, cancellationToken) is { } found)
        {
            return found;
        }

        var supplier = new Supplier { Name = text, CreatedAtUtc = now, UpdatedAtUtc = now };
        context.Suppliers.Add(supplier);
        SetKeys(context, supplier);
        await context.SaveChangesAsync(cancellationToken);
        context.Entry(supplier).State = EntityState.Detached;
        return (supplier.Id, supplier.Name);
    }

    /// <summary>Cadastra e liga os fornecedores digitados nos produtos que ainda não estão ligados a um cadastro.</summary>
    public static async Task<int> LinkProductsAsync(LabelStudioDbContext context, DateTime now, CancellationToken cancellationToken)
    {
        var names = await context.ProductFamilies
            .Where(family => family.SupplierId == null && family.Supplier != string.Empty)
            .Select(family => family.Supplier)
            .Distinct()
            .ToListAsync(cancellationToken);
        foreach (var name in names)
        {
            var (id, canonical) = await ResolveAsync(context, name, now, cancellationToken);
            if (id is null)
            {
                continue;
            }

            await context.ProductFamilies
                .Where(family => family.SupplierId == null && family.Supplier == name)
                .ExecuteUpdateAsync(update => update.SetProperty(family => family.SupplierId, id).SetProperty(family => family.Supplier, canonical), cancellationToken);
        }

        return names.Count;
    }

    /// <summary>Preenche as colunas de pesquisa: o nome sem acentos, que não se repete, e o texto pesquisável.</summary>
    public static void SetKeys(LabelStudioDbContext context, Supplier supplier)
    {
        context.Entry(supplier).Property<string>(SupplierTable.NameKey).CurrentValue = SearchText.Normalize(supplier.Name);
        context.SetSearchText(
            supplier,
            supplier.Name,
            supplier.CompanyName,
            supplier.Document,
            TaxDocument.Format(supplier.Document),
            supplier.ContactName,
            supplier.Phone,
            BrazilianFormat.Phone(supplier.Phone),
            supplier.WhatsApp,
            BrazilianFormat.Phone(supplier.WhatsApp),
            supplier.Email,
            supplier.City);
    }

    private static async Task<(int? Id, string Name)?> FindAsync(LabelStudioDbContext context, string name, CancellationToken cancellationToken)
    {
        var key = SearchText.Normalize(name);
        var found = await context.Suppliers
            .AsNoTracking()
            .Where(supplier => EF.Property<string>(supplier, SupplierTable.NameKey) == key)
            .Select(supplier => new { supplier.Id, supplier.Name })
            .FirstOrDefaultAsync(cancellationToken);
        return found is null ? null : (found.Id, found.Name);
    }
}
