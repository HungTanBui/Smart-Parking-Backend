namespace SmartParking.Session.Application.Features.Sessions.Services;

/// <summary>
/// Configuration options controlling active session pre-expiry, overstay, and long-stay monitoring.
/// </summary>
public sealed class OverstayMonitorOptions
{
    /// <summary>Configuration section name (<c>OverstayMonitor</c>).</summary>
    public const string SectionName = "OverstayMonitor";

    /// <summary>Gets or sets whether background overstay monitoring is enabled.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Gets or sets the polling interval in seconds between monitoring sweeps.</summary>
    public int PollIntervalSeconds { get; set; } = 60;

    /// <summary>Gets or sets how many minutes before booked end time to send a pre-expiry reminder.</summary>
    public int PreExpiryWarningMinutes { get; set; } = 15;

    /// <summary>Gets or sets the stage-1 overstay threshold in minutes past booked end time.</summary>
    public int OverstayStage1Minutes { get; set; } = 5;

    /// <summary>Gets or sets the stage-2 overstay threshold in minutes past booked end time.</summary>
    public int OverstayStage2Minutes { get; set; } = 30;

    /// <summary>Gets or sets the stage-3 overstay threshold in minutes past booked end time.</summary>
    public int OverstayStage3Minutes { get; set; } = 120;

    /// <summary>Gets or sets the continuous parking duration in hours before alerting walk-in owners.</summary>
    public int WalkInLongStayHours { get; set; } = 24;
}
