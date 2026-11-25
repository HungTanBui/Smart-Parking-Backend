using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace SmartParking.Payment.Persistence.Context;

/// <summary>
/// Converts DateTime values to and from UTC for EF Core persistence.
/// </summary>
public class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
{
    /// <summary>
    /// Initializes a new instance of UtcDateTimeConverter.
    /// </summary>
    public UtcDateTimeConverter()
        : base(
            v => v.Kind == DateTimeKind.Utc ? v : DateTime.SpecifyKind(v, DateTimeKind.Utc),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
    {
    }
}

