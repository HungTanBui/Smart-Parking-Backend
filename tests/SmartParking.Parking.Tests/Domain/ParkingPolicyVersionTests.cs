using FluentAssertions;
using SmartParking.Parking.Domain.Entities;
using SmartParking.Parking.Domain.ValueObjects;

namespace SmartParking.Parking.Tests.Domain;

/// <summary>
/// Tests for <see cref="ParkingPolicyVersion"/>.
/// </summary>
public class ParkingPolicyVersionTests
{
    /// <summary>
    /// Verifies a draft cannot be superseded, and a <c>"null"</c> clause payload reads back as no clauses.
    /// </summary>
    [Fact]
    public void ParkingPolicyVersion_DraftCannotBeSuperseded_AndNullClausesReadEmpty()
    {
        var draft = ParkingPolicyVersion.CreateDraft(
            Guid.NewGuid(), 1, "Policy", [new PolicyClause("Rule", "Body")], DateTime.UtcNow);
        Assert.Throws<InvalidOperationException>(() => draft.Supersede(DateTime.UtcNow));

        typeof(ParkingPolicyVersion).GetProperty(nameof(ParkingPolicyVersion.ClausesJson))!.SetValue(draft, "null");
        draft.GetClauses().Should().BeEmpty();
    }
}
