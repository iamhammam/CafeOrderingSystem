namespace CafeOrdering.Application.Analytics;

public static class CafeTimeZone
{
    /// <summary>Resolves the configured IANA/Windows zone id; Amman by default; UTC when nothing is available on this machine.</summary>
    public static TimeZoneInfo Resolve(string? configured)
    {
        foreach (var id in new[] { configured, "Asia/Amman", "Jordan Standard Time" })
        {
            if (string.IsNullOrWhiteSpace(id)) continue;
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.Utc;
    }
}

public static class DateRange
{
    /// <summary>Whole local days [from, to] expressed as an inclusive UTC range.</summary>
    public static (DateTimeOffset FromUtc, DateTimeOffset ToUtc) FromLocalDates(DateOnly from, DateOnly to, TimeZoneInfo zone)
    {
        if (to < from) throw new ArgumentException("'to' must not be before 'from'.", nameof(to));
        return (StartOfDayUtc(from, zone), StartOfDayUtc(to.AddDays(1), zone).AddTicks(-1));
    }

    public static DateOnly LocalDate(DateTimeOffset instant, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime);

    private static DateTimeOffset StartOfDayUtc(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local)) local = local.AddHours(1); // midnight skipped by a DST jump
        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }
}
