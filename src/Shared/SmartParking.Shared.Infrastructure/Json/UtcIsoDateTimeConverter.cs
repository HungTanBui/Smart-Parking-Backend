using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmartParking.Shared.Infrastructure.Json;

/// <summary>
/// Serializes <see cref="DateTime"/> to a standardized UTC ISO 8601 string ending with 'Z' and 3-digit millisecond precision (yyyy-MM-ddTHH:mm:ss.fffZ).
/// </summary>
public sealed class UtcIsoDateTimeConverter : JsonConverter<DateTime>
{
    private const string IsoUtcFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";

    /// <summary>
    /// Reads and converts the JSON string to a UTC <see cref="DateTime"/>.
    /// </summary>
    /// <param name="reader">The reader to read from.</param>
    /// <param name="typeToConvert">The type being converted.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>A UTC <see cref="DateTime"/>.</returns>
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var str = reader.GetString();
        if (string.IsNullOrWhiteSpace(str))
        {
            return default;
        }

        if (DateTimeOffset.TryParse(str, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dto))
        {
            return dto.UtcDateTime;
        }

        var dt = DateTime.Parse(str, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
        return DateTime.SpecifyKind(dt, DateTimeKind.Utc);
    }

    /// <summary>
    /// Writes the <see cref="DateTime"/> value as a standardized UTC ISO 8601 string.
    /// </summary>
    /// <param name="writer">The writer to write to.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="options">The serializer options.</param>
    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        var utc = value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
        writer.WriteStringValue(utc.ToString(IsoUtcFormat, CultureInfo.InvariantCulture));
    }
}

/// <summary>
/// Serializes nullable <see cref="DateTime"/> to a standardized UTC ISO 8601 string ending with 'Z' and 3-digit millisecond precision.
/// </summary>
public sealed class UtcIsoNullableDateTimeConverter : JsonConverter<DateTime?>
{
    private const string IsoUtcFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";

    /// <summary>
    /// Reads and converts the JSON string to a nullable UTC <see cref="DateTime"/>.
    /// </summary>
    /// <param name="reader">The reader to read from.</param>
    /// <param name="typeToConvert">The type being converted.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>A nullable UTC <see cref="DateTime"/>.</returns>
    public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var str = reader.GetString();
        if (string.IsNullOrWhiteSpace(str))
        {
            return null;
        }

        if (DateTimeOffset.TryParse(str, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dto))
        {
            return dto.UtcDateTime;
        }

        var dt = DateTime.Parse(str, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
        return DateTime.SpecifyKind(dt, DateTimeKind.Utc);
    }

    /// <summary>
    /// Writes the nullable <see cref="DateTime"/> value as a standardized UTC ISO 8601 string or null.
    /// </summary>
    /// <param name="writer">The writer to write to.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="options">The serializer options.</param>
    public override void Write(Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options)
    {
        if (!value.HasValue)
        {
            writer.WriteNullValue();
            return;
        }

        var utc = value.Value.Kind == DateTimeKind.Utc ? value.Value : value.Value.ToUniversalTime();
        writer.WriteStringValue(utc.ToString(IsoUtcFormat, CultureInfo.InvariantCulture));
    }
}

/// <summary>
/// Serializes <see cref="DateTimeOffset"/> to a standardized UTC ISO 8601 string ending with 'Z' and 3-digit millisecond precision (yyyy-MM-ddTHH:mm:ss.fffZ).
/// </summary>
public sealed class UtcIsoDateTimeOffsetConverter : JsonConverter<DateTimeOffset>
{
    private const string IsoUtcFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";

    /// <summary>
    /// Reads and converts the JSON string to a UTC <see cref="DateTimeOffset"/>.
    /// </summary>
    /// <param name="reader">The reader to read from.</param>
    /// <param name="typeToConvert">The type being converted.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>A UTC <see cref="DateTimeOffset"/>.</returns>
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var str = reader.GetString();
        if (string.IsNullOrWhiteSpace(str))
        {
            return default;
        }

        if (DateTimeOffset.TryParse(str, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dto))
        {
            return dto.ToUniversalTime();
        }

        return DateTimeOffset.Parse(str, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal).ToUniversalTime();
    }

    /// <summary>
    /// Writes the <see cref="DateTimeOffset"/> value as a standardized UTC ISO 8601 string.
    /// </summary>
    /// <param name="writer">The writer to write to.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="options">The serializer options.</param>
    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.ToUniversalTime().ToString(IsoUtcFormat, CultureInfo.InvariantCulture));
    }
}

/// <summary>
/// Serializes nullable <see cref="DateTimeOffset"/> to a standardized UTC ISO 8601 string ending with 'Z' and 3-digit millisecond precision.
/// </summary>
public sealed class UtcIsoNullableDateTimeOffsetConverter : JsonConverter<DateTimeOffset?>
{
    private const string IsoUtcFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";

    /// <summary>
    /// Reads and converts the JSON string to a nullable UTC <see cref="DateTimeOffset"/>.
    /// </summary>
    /// <param name="reader">The reader to read from.</param>
    /// <param name="typeToConvert">The type being converted.</param>
    /// <param name="options">The serializer options.</param>
    /// <returns>A nullable UTC <see cref="DateTimeOffset"/>.</returns>
    public override DateTimeOffset? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var str = reader.GetString();
        if (string.IsNullOrWhiteSpace(str))
        {
            return null;
        }

        if (DateTimeOffset.TryParse(str, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dto))
        {
            return dto.ToUniversalTime();
        }

        return DateTimeOffset.Parse(str, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal).ToUniversalTime();
    }

    /// <summary>
    /// Writes the nullable <see cref="DateTimeOffset"/> value as a standardized UTC ISO 8601 string or null.
    /// </summary>
    /// <param name="writer">The writer to write to.</param>
    /// <param name="value">The value to write.</param>
    /// <param name="options">The serializer options.</param>
    public override void Write(Utf8JsonWriter writer, DateTimeOffset? value, JsonSerializerOptions options)
    {
        if (!value.HasValue)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStringValue(value.Value.ToUniversalTime().ToString(IsoUtcFormat, CultureInfo.InvariantCulture));
    }
}

