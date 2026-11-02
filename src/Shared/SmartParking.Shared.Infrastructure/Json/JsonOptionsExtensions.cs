using System.Text.Json;

namespace SmartParking.Shared.Infrastructure.Json;

/// <summary>
/// Provides extension methods for registering standardized UTC date-time JSON converters.
/// </summary>
public static class JsonOptionsExtensions
{
    /// <summary>
    /// Configures <see cref="JsonSerializerOptions"/> to serialize all <see cref="DateTime"/> and <see cref="DateTimeOffset"/> properties
    /// into standard UTC ISO 8601 strings ending with 'Z' and 3-digit millisecond precision (yyyy-MM-ddTHH:mm:ss.fffZ).
    /// </summary>
    /// <param name="options">The <see cref="JsonSerializerOptions"/> to configure.</param>
    /// <returns>The configured <see cref="JsonSerializerOptions"/>.</returns>
    public static JsonSerializerOptions AddUtcIsoDateTimeConverters(this JsonSerializerOptions options)
    {
        options.Converters.Add(new UtcIsoDateTimeConverter());
        options.Converters.Add(new UtcIsoNullableDateTimeConverter());
        options.Converters.Add(new UtcIsoDateTimeOffsetConverter());
        options.Converters.Add(new UtcIsoNullableDateTimeOffsetConverter());
        return options;
    }
}

