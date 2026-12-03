namespace SmartParking.Workforce.Application.Features.StaffAttendance;

/// <summary>
/// A liveness direction for the client to show before capturing face images.
/// </summary>
/// <param name="Challenge">The requested liveness direction.</param>
public sealed record FaceChallengeDto(string Challenge);
