using FluentAssertions;
using SmartParking.Parking.Application.Features.Slots.Queries.GetAllSlots;
using SmartParking.Parking.Application.Features.Slots.Queries.GetFacilityInfo;

namespace SmartParking.Parking.Tests.Application.Queries;

/// <summary>
/// Tests for convenience constructors on slot queries.
/// </summary>
public class QueryOverloadTests
{
    /// <summary>
    /// Verifies the <see cref="Guid"/> convenience constructors of <see cref="GetAllSlotsQuery"/> and
    /// <see cref="GetFacilityInfoQuery"/> convert the lot id and leave it null when omitted.
    /// </summary>
    [Fact]
    public void QueryOverloads_ConvertGuidLotIdAndKeepNull()
    {
        var lotGuid = Guid.NewGuid();

        new GetAllSlotsQuery(1, lotGuid).LotId.Should().Be(lotGuid.ToString());
        new GetAllSlotsQuery(null, (Guid?)null).LotId.Should().BeNull();

        new GetFacilityInfoQuery(lotGuid).LotId.Should().Be(lotGuid.ToString());
        new GetFacilityInfoQuery((Guid?)null).LotId.Should().BeNull();
    }
}
