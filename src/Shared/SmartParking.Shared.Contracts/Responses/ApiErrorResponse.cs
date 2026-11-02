using System.Text.Json.Serialization;

namespace SmartParking.Shared.Contracts.Responses;

/// <summary>
/// Standard API error response envelope following project unified conventions.
/// </summary>
public class ApiErrorResponse
{
    /// <summary>Always false for error responses.</summary>
    public bool Success { get; set; } = false;

    /// <summary>Human-readable error description.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>Standardized upper-snake-case business or system error code.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ErrorCode { get; set; }

    /// <summary>Optional validation error dictionary mapped by camelCase field name.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IDictionary<string, string[]>? Errors { get; set; }

    /// <summary>
    /// Creates a failed API error response.
    /// </summary>
    /// <param name="message">Human-readable error message.</param>
    /// <param name="errorCode">Standard error code.</param>
    /// <param name="errors">Field-level validation error messages.</param>
    /// <returns>A new <see cref="ApiErrorResponse"/> instance.</returns>
    public static ApiErrorResponse Fail(
        string message,
        string? errorCode = null,
        IDictionary<string, string[]>? errors = null) =>
        new()
        {
            Success = false,
            Message = message,
            ErrorCode = errorCode,
            Errors = errors
        };
}

