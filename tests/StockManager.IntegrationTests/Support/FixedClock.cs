namespace StockManager.IntegrationTests.Support;

/// <summary>Relógio parado, que só anda quando o teste manda. O fuso é o de Brasília, sem horário de verão.</summary>
internal sealed class FixedClock : TimeProvider
{
    private static readonly TimeZoneInfo Brasilia = TimeZoneInfo.CreateCustomTimeZone("Teste", TimeSpan.FromHours(-3), "Brasília", "Brasília");

    /// <summary>Segunda-feira, 14 de dezembro de 2026, meio-dia em Brasília.</summary>
    public DateTimeOffset Now { get; set; } = new(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);

    public override TimeZoneInfo LocalTimeZone => Brasilia;

    public override DateTimeOffset GetUtcNow() => Now;
}
