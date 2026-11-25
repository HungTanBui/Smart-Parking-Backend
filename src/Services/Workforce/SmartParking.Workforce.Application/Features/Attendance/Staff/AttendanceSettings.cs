namespace SmartParking.Workforce.Application.Features.StaffAttendance;

/// <summary>
/// Attendance switches read from configuration ("Attendance" section).
/// </summary>
/// <param name="GeofenceEnabled">
/// Whether clock-in/out location is checked against the 300 m lot geofence. Off by default: the team has no
/// real lot yet and desktop browsers locate by IP (kilometres off). When off, a matched face alone auto-approves.
/// </param>
public sealed record AttendanceSettings(bool GeofenceEnabled = false)
{
    public const string SectionName = "Attendance";
}
