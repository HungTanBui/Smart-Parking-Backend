namespace SmartParking.Parking.Domain.Enums;

/// <summary>Why a check-in got a dynamic price multiplier above 1.0 (US-6.2).</summary>
public enum DynamicPricingReason
{
    None = 0,
    PeakHour = 1,
    HighOccupancy = 2,
    PeakHourAndHighOccupancy = 3
}
