namespace SmartParking.Workforce.API.DTOs;

/// <summary>One frame (data URL) for the guided-capture pose check.</summary>
public sealed class FacePoseCheckRequest
{
    public string Image { get; set; } = string.Empty;
}

/// <summary>Face enrollment: 2–6 frames taken in one go (look straight, then turn the head) and the consent tick.</summary>
public sealed class EnrollFaceRequest
{
    public List<string> Images { get; set; } = [];

    /// <summary>turnLeft | turnRight – the direction the app asked for (from GET /api/v1/staff/face-challenge).</summary>
    public string? Challenge { get; set; }

    /// <summary>Must be true: consent to process biometric data for attendance only (Decree 13/2023).</summary>
    public bool Consent { get; set; }
}

public sealed class RejectFaceEnrollmentRequest
{
    public string Reason { get; set; } = string.Empty;
}
