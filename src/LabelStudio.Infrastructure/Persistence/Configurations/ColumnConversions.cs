using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace LabelStudio.Infrastructure.Persistence.Configurations;

/// <summary>
/// Dinheiro em centavos e quantidades em milésimos, sempre inteiros: o SQLite não tem tipo decimal e valores de ponto flutuante
/// acumulariam erros nas somas.
/// </summary>
internal static class ColumnConversions
{
    public const int CentsPerUnit = 100;
    public const int ThousandthsPerUnit = 1000;

    private static readonly ValueConverter<decimal, long> Cents = new(
        value => (long)decimal.Round(value * CentsPerUnit),
        cents => (decimal)cents / CentsPerUnit);

    private static readonly ValueConverter<decimal, long> Thousandths = new(
        value => (long)decimal.Round(value * ThousandthsPerUnit),
        thousandths => (decimal)thousandths / ThousandthsPerUnit);

    public static void HasCents(this PropertyBuilder<decimal> property) => Convert(property, Cents, "Cents");

    public static void HasCents(this PropertyBuilder<decimal?> property) => Convert(property, Cents, "Cents");

    public static PropertyBuilder HasThousandths(this PropertyBuilder<decimal> property) => Convert(property, Thousandths, "Thousandths");

    public static PropertyBuilder HasThousandths(this PropertyBuilder<decimal?> property) => Convert(property, Thousandths, "Thousandths");

    private static PropertyBuilder Convert(PropertyBuilder property, ValueConverter converter, string suffix) =>
        property.HasColumnName(property.Metadata.Name + suffix).HasConversion(converter);
}
