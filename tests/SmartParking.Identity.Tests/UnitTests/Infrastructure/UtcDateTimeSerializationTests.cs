using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using SmartParking.Identity.Persistence;
using SmartParking.Shared.Infrastructure.Json;
using Xunit;

namespace SmartParking.Identity.Tests.UnitTests.Infrastructure;

/// <summary>
/// Unit tests verifying unified UTC ISO 8601 DateTime and DateTimeOffset serialization and EF Core DbContext converters.
/// </summary>
public class UtcDateTimeSerializationTests
{
    private static readonly Regex UtcIsoRegex = new(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z$", RegexOptions.Compiled);

    private readonly JsonSerializerOptions _jsonOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="UtcDateTimeSerializationTests"/> class.
    /// </summary>
    public UtcDateTimeSerializationTests()
    {
        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        }.AddUtcIsoDateTimeConverters();
    }

    private sealed record TestModel(
        DateTime CreatedAt,
        DateTime? UpdatedAt,
        DateTimeOffset AssignedFrom,
        DateTimeOffset? AssignedTo);

    /// <summary>
    /// Verifies that UTC DateTime is serialized with 3-digit milliseconds and a trailing 'Z'.
    /// </summary>
    [Fact]
    public void Serialize_UtcDateTime_ShouldMatchIsoUtcPattern()
    {
        // Arrange
        var model = new TestModel(
            CreatedAt: new DateTime(2026, 10, 28, 3, 18, 25, 88, DateTimeKind.Utc),
            UpdatedAt: new DateTime(2026, 10, 28, 3, 18, 25, 888, DateTimeKind.Utc),
            AssignedFrom: new DateTimeOffset(2026, 10, 28, 3, 18, 25, 88, TimeSpan.Zero),
            AssignedTo: null);

        // Act
        var json = JsonSerializer.Serialize(model, _jsonOptions);

        // Assert
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var createdAtStr = root.GetProperty("createdAt").GetString()!;
        var updatedAtStr = root.GetProperty("updatedAt").GetString()!;
        var assignedFromStr = root.GetProperty("assignedFrom").GetString()!;

        UtcIsoRegex.IsMatch(createdAtStr).Should().BeTrue($"'{createdAtStr}' should match yyyy-MM-ddTHH:mm:ss.fffZ");
        UtcIsoRegex.IsMatch(updatedAtStr).Should().BeTrue($"'{updatedAtStr}' should match yyyy-MM-ddTHH:mm:ss.fffZ");
        UtcIsoRegex.IsMatch(assignedFromStr).Should().BeTrue($"'{assignedFromStr}' should match yyyy-MM-ddTHH:mm:ss.fffZ");
        root.GetProperty("assignedTo").ValueKind.Should().Be(JsonValueKind.Null);
    }

    /// <summary>
    /// Verifies that DateTime with Unspecified or Local Kind is converted to UTC with 'Z'.
    /// </summary>
    [Fact]
    public void Serialize_UnspecifiedAndLocalDateTime_ShouldAlwaysHaveZ()
    {
        // Arrange
        var unspecified = new DateTime(2026, 10, 28, 10, 0, 0, DateTimeKind.Unspecified);
        var offsetWithPositive7 = new DateTimeOffset(2026, 10, 28, 17, 0, 0, TimeSpan.FromHours(7));

        var model = new TestModel(
            CreatedAt: unspecified,
            UpdatedAt: null,
            AssignedFrom: offsetWithPositive7,
            AssignedTo: null);

        // Act
        var json = JsonSerializer.Serialize(model, _jsonOptions);

        // Assert
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var createdAtStr = root.GetProperty("createdAt").GetString()!;
        var assignedFromStr = root.GetProperty("assignedFrom").GetString()!;

        createdAtStr.Should().EndWith("Z");
        assignedFromStr.Should().EndWith("Z");
        assignedFromStr.Should().Be("2026-10-28T10:00:00.000Z");
    }

    /// <summary>
    /// Verifies that deserialization parses ISO strings and sets DateTimeKind to UTC.
    /// </summary>
    [Fact]
    public void Deserialize_IsoString_ShouldProduceUtcKind()
    {
        // Arrange
        var json = "{\"createdAt\":\"2026-10-28T03:18:25.088Z\",\"updatedAt\":null,\"assignedFrom\":\"2026-10-28T10:18:25.088+07:00\",\"assignedTo\":null}";

        // Act
        var result = JsonSerializer.Deserialize<TestModel>(json, _jsonOptions);

        // Assert
        result.Should().NotBeNull();
        result!.CreatedAt.Kind.Should().Be(DateTimeKind.Utc);
        result.CreatedAt.Hour.Should().Be(3);
        result.AssignedFrom.Offset.Should().Be(TimeSpan.Zero);
        result.AssignedFrom.Hour.Should().Be(3);
    }

    /// <summary>
    /// Verifies that UtcDateTimeConverter marks values read from database as UTC.
    /// </summary>
    [Fact]
    public void UtcDateTimeConverter_ConvertsUnspecifiedKindToUtc()
    {
        // Arrange
        var converter = new UtcDateTimeConverter();
        var convertFromProvider = converter.ConvertFromProviderExpression.Compile();
        var convertToProvider = converter.ConvertToProviderExpression.Compile();

        var dbValue = new DateTime(2026, 10, 28, 3, 18, 25, DateTimeKind.Unspecified);

        // Act
        var readBack = convertFromProvider(dbValue);
        var stored = convertToProvider(readBack);

        // Assert
        readBack.Kind.Should().Be(DateTimeKind.Utc);
        stored.Kind.Should().Be(DateTimeKind.Utc);
    }
}
