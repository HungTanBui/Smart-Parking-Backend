using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Session.Persistence.Context;
using SmartParking.Shared.Infrastructure.Json;
using Xunit;

namespace SmartParking.Session.Tests.Domain;

/// <summary>
/// Unit tests verifying DateTime behavior and ISO 8601 UTC formatting for Session entities and DTOs.
/// </summary>
public class SessionDateTimeSerializationTests
{
    private static readonly Regex UtcIsoRegex = new(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z$", RegexOptions.Compiled);

    private readonly JsonSerializerOptions _jsonOptions;

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionDateTimeSerializationTests"/> class.
    /// </summary>
    public SessionDateTimeSerializationTests()
    {
        _jsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        }.AddUtcIsoDateTimeConverters();
    }

    /// <summary>
    /// Verifies that Session UtcDateTimeConverter marks values read from database as UTC.
    /// </summary>
    [Fact]
    public void SessionUtcDateTimeConverter_ConvertsUnspecifiedKindToUtc()
    {
        // Arrange
        var converter = new UtcDateTimeConverter();
        var convertFromProvider = converter.ConvertFromProviderExpression.Compile();
        var convertToProvider = converter.ConvertToProviderExpression.Compile();

        var dbValue = new DateTime(2026, 10, 28, 3, 30, 0, DateTimeKind.Unspecified);

        // Act
        var readBack = convertFromProvider(dbValue);
        var stored = convertToProvider(readBack);

        // Assert
        readBack.Kind.Should().Be(DateTimeKind.Utc);
        stored.Kind.Should().Be(DateTimeKind.Utc);
    }

    /// <summary>
    /// Verifies that ParkingSessionDto From factory sets EntryTimeUtc and ExitTimeUtc, and serializes to ISO UTC format.
    /// </summary>
    [Fact]
    public void ParkingSessionDto_Serialization_ShouldIncludeUtcIsoTimestamps()
    {
        // Arrange
        var entryTime = new DateTime(2026, 10, 28, 3, 30, 0, DateTimeKind.Utc);
        var exitTime = new DateTime(2026, 10, 28, 5, 0, 0, DateTimeKind.Utc);

        var session = ParkingSession.CreateCheckIn(
            id: Guid.NewGuid(),
            parkingLotId: Guid.NewGuid(),
            slotId: Guid.NewGuid(),
            slotCode: "A-01",
            entryLicensePlate: "51A-12345",
            entryFullImagePath: "/storage/full.jpg",
            entryCroppedPlatePath: "/storage/plate.jpg",
            entryConfidence: 95.0,
            entryAutoAccepted: true,
            pricing: SessionPricingSnapshot.Default,
            vehicleType: "Car",
            entryTimeUtc: entryTime);

        session.CompleteCheckOut(
            exitLicensePlate: "51A-12345",
            exitFullImagePath: "/storage/exit-full.jpg",
            exitCroppedPlatePath: "/storage/exit-plate.jpg",
            exitConfidence: 96.0,
            exitTimeUtc: exitTime);

        var dto = ParkingSessionDto.From(session);

        // Act
        var json = JsonSerializer.Serialize(dto, _jsonOptions);

        // Assert
        dto.EntryTimeUtc.Should().Be(entryTime);
        dto.ExitTimeUtc.Should().Be(exitTime);

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var entryUtcStr = root.GetProperty("entryTimeUtc").GetString()!;
        var exitUtcStr = root.GetProperty("exitTimeUtc").GetString()!;

        UtcIsoRegex.IsMatch(entryUtcStr).Should().BeTrue();
        UtcIsoRegex.IsMatch(exitUtcStr).Should().BeTrue();
        entryUtcStr.Should().EndWith("Z");
        exitUtcStr.Should().EndWith("Z");
    }
}
