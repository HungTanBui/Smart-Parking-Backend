using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace SmartParking.Workforce.Persistence.Context;

/// <summary>
/// Ensures all DateTime values stored in SQL Server datetime2 have DateTimeKind.Utc when read back.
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
