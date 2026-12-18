using LabelStudio.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace LabelStudio.Infrastructure.Persistence;

/// <summary>Numeração da loja. Precisa ser usada dentro da transação que grava o número, para que ele não seja perdido nem repetido.</summary>
internal static class NumberSequences
{
    private const string ProductCodePrefix = "PRD-";

    /// <summary>
    /// Códigos internos têm 10 números e são impressos em CODE 128. Nenhum código oficial tem esse tamanho, portanto os dois nunca se
    /// confundem.
    /// </summary>
    private const long BarcodeBase = 1_000_000_000;

    public static async Task<long> NextAsync(LabelStudioDbContext context, string name, CancellationToken cancellationToken)
    {
        var values = await context.Database
            .SqlQuery<long>(
                $"""
                INSERT INTO "NumberSequences" ("Name", "Value") VALUES ({name}, 1)
                ON CONFLICT ("Name") DO UPDATE SET "Value" = "Value" + 1 RETURNING "Value"
                """)
            .ToListAsync(cancellationToken);
        return values[0];
    }

    /// <summary>Próximo código de produto, pulando os que alguém já tenha digitado.</summary>
    public static async Task<string> NextProductCodeAsync(LabelStudioDbContext context, CancellationToken cancellationToken)
    {
        while (true)
        {
            var code = ProductCodePrefix + (await NextAsync(context, NumberSequence.ProductCode, cancellationToken)).ToString("000000", null);
            if (!await IsCodeUsedAsync(context, code, cancellationToken))
            {
                return code;
            }
        }
    }

    /// <summary>Próximo código de barras interno, pulando os que já existam.</summary>
    public static async Task<string> NextBarcodeAsync(LabelStudioDbContext context, CancellationToken cancellationToken)
    {
        while (true)
        {
            var barcode = (BarcodeBase + await NextAsync(context, NumberSequence.Barcode, cancellationToken)).ToString("0", null);
            if (!await context.Products.AnyAsync(product => product.Barcode == barcode, cancellationToken))
            {
                return barcode;
            }
        }
    }

    public static async Task<bool> IsCodeUsedAsync(LabelStudioDbContext context, string code, CancellationToken cancellationToken) =>
        await context.Products.AnyAsync(product => product.Code == code, cancellationToken)
        || await context.ProductFamilies.AnyAsync(family => family.Code == code, cancellationToken);
}
