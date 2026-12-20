namespace LabelStudio.Application.DTOs;

/// <summary>Dias do calendário de quem usa, com o primeiro e o último incluídos. O banco guarda horários em UTC.</summary>
public sealed record DateRange(DateOnly? From = null, DateOnly? To = null)
{
    public static DateRange Day(DateOnly day) => new(day, day);

    public static DateRange MonthOf(DateOnly day)
    {
        var first = new DateOnly(day.Year, day.Month, 1);
        return new DateRange(first, first.AddMonths(1).AddDays(-1));
    }

    /// <summary>Verdadeiro quando o dia está dentro do período.</summary>
    public bool Contains(DateOnly day) => (From is null || day >= From) && (To is null || day <= To);

    /// <summary>Primeiro instante do período.</summary>
    public DateTime? GetStartUtc(TimeZoneInfo zone) => From is { } day ? ToUtc(day, zone) : null;

    /// <summary>Primeiro instante depois do período.</summary>
    public DateTime? GetEndUtc(TimeZoneInfo zone) => To is { } day ? ToUtc(day.AddDays(1), zone) : null;

    private static DateTime ToUtc(DateOnly day, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var midnight = day.ToDateTime(TimeOnly.MinValue);

        // Onde o horário de verão começa à meia-noite, ela não existe nesse dia.
        return TimeZoneInfo.ConvertTimeToUtc(zone.IsInvalidTime(midnight) ? midnight.AddHours(1) : midnight, zone);
    }
}
