using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CafeOrdering.Infrastructure.Persistence;

/// <summary>
/// Money is stored as an integer number of fils (1/1000 JOD). This keeps SQL SUM/ORDER BY exact on every provider
/// (SQLite has no real decimal type) and makes the Manager analytics queries cheap. Domain scale is 3 decimals.
/// </summary>
public sealed class MoneyConverter : ValueConverter<decimal, long>
{
    public MoneyConverter()
        : base(v => (long)decimal.Round(v * 1000m, 0, MidpointRounding.AwayFromZero), v => v / 1000m)
    {
    }
}

/// <summary>DateTimeOffset as UTC ticks: sortable and comparable in SQL on every provider.</summary>
public sealed class UtcTicksConverter : ValueConverter<DateTimeOffset, long>
{
    public UtcTicksConverter()
        : base(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero))
    {
    }
}
