namespace SmartParking.Payment.Application.Common.Settings;

/// <summary>
/// Configuration options controlling automated unpaid parking session debt reminders.
/// </summary>
public sealed class DebtReminderOptions
{
    /// <summary>
    /// Configuration section name in <c>appsettings.json</c>.
    /// </summary>
    public const string SectionName = "DebtReminder";

    /// <summary>
    /// Gets or sets whether the automated debt reminder background worker is enabled.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the polling interval in minutes between reminder sweeps.
    /// </summary>
    public int PollIntervalMinutes { get; set; } = 15;

    /// <summary>
    /// Gets or sets the minimum elapsed minutes after session exit before sending the first reminder (<c>r1</c>).
    /// </summary>
    public int FirstReminderMinutes { get; set; } = 30;

    /// <summary>
    /// Gets or sets the minimum elapsed hours before escalating to the second reminder (<c>r2</c>).
    /// </summary>
    public int SecondReminderHours { get; set; } = 24;

    /// <summary>
    /// Gets or sets the minimum elapsed hours before escalating to the final reminder (<c>r3</c>).
    /// </summary>
    public int ThirdReminderHours { get; set; } = 72;

    /// <summary>
    /// Gets or sets how many days back to inspect completed sessions and expired debt payments.
    /// </summary>
    public int LookbackDays { get; set; } = 7;

    /// <summary>
    /// Gets or sets the maximum number of completed sessions fetched per sweep.
    /// </summary>
    public int BatchSize { get; set; } = 200;
}
