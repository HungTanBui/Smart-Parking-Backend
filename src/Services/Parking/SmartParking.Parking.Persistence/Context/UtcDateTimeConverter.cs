using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace SmartParking.Parking.Infrastructure.Persistence.Context;

/// <summary>
/// SQL Server datetime2 has no time zone, so EF reads values back with Kind = Unspecified.
/// Everything is written in UTC; this converter marks values read back as UTC.
/// </summary>
public class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="UtcDateTimeConverter"/> class.
    /// </summary>
    public UtcDateTimeConverter()
        : base(
            v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
    {
    }
}

