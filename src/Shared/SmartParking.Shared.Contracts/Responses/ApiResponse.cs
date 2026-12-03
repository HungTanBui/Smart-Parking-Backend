using System.Text.Json.Serialization;

namespace SmartParking.Shared.Contracts.Responses;

/// <summary>
/// Unified API response envelope for all services across Smart Parking System.
/// When serialized, null properties (such as ErrorCode on success, or Data on failure) are omitted.
/// </summary>
/// <typeparam name="T">The type of the response payload.</typeparam>
public class ApiResponse<T>
{
    /// <summary>Indicates whether the request succeeded.</summary>
    public bool Success { get; set; } = true;

    /// <summary>Human-readable feedback or status message.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>Data payload returned on success.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public T? Data { get; set; }

    /// <summary>Upper-snake-case standard error code when request fails.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ErrorCode { get; set; }

    /// <summary>Field-level validation error messages mapped by camelCase property names.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IDictionary<string, string[]>? Errors { get; set; }

    /// <summary>
    /// Creates a successful API response envelope with data.
    /// </summary>
    /// <param name="data">Response payload data.</param>
    /// <param name="message">Human-readable success message.</param>
    /// <returns>A new <see cref="ApiResponse{T}"/> instance.</returns>
    public static ApiResponse<T> Ok(T data, string message = "Success") =>
        new() { Success = true, Message = message, Data = data };

    /// <summary>
    /// Creates a failed API response envelope.
    /// </summary>
    /// <param name="message">Error description message.</param>
    /// <param name="errorCode">Standard business/system error code.</param>
    /// <param name="errors">Optional dictionary of validation errors.</param>
    /// <returns>A new <see cref="ApiErrorResponse"/> instance.</returns>
    public static ApiErrorResponse Fail(
        string message,
        string? errorCode = null,
        IDictionary<string, string[]>? errors = null) =>
        new() { Success = false, Message = message, ErrorCode = errorCode, Errors = errors };

    /// <summary>
    /// Creates a failed API response envelope with dictionary errors (backward compatibility).
    /// </summary>
    /// <param name="message">Error description message.</param>
    /// <param name="errors">Dictionary of validation errors.</param>
    /// <returns>A new <see cref="ApiErrorResponse"/> instance.</returns>
    public static ApiErrorResponse Fail(string message, IDictionary<string, string[]>? errors) =>
        new() { Success = false, Message = message, ErrorCode = "VALIDATION_ERROR", Errors = errors };
}

/// <summary>
/// Non-generic API response helper for operations returning no specific payload.
/// </summary>
public class ApiResponse : ApiResponse<object>
{
    /// <summary>
    /// Creates a successful API response envelope without typed payload.
    /// </summary>
    /// <param name="message">Success message.</param>
    /// <returns>A new <see cref="ApiResponse"/> instance.</returns>
    public static ApiResponse SuccessResult(string message = "Success") =>
        new() { Success = true, Message = message };

    /// <summary>
    /// Creates a failed API response envelope without typed payload.
    /// </summary>
    /// <param name="message">Error message.</param>
    /// <param name="errorCode">Standard error code.</param>
    /// <param name="errors">Optional dictionary of validation errors.</param>
    /// <returns>A new <see cref="ApiErrorResponse"/> instance.</returns>
    public static ApiErrorResponse FailureResult(
        string message,
        string? errorCode = null,
        IDictionary<string, string[]>? errors = null) =>
        new() { Success = false, Message = message, ErrorCode = errorCode, Errors = errors };

    /// <summary>
    /// Creates a failed API response envelope with dictionary errors (backward compatibility).
    /// </summary>
    /// <param name="message">Error message.</param>
    /// <param name="errors">Dictionary of validation errors.</param>
    /// <returns>A new <see cref="ApiErrorResponse"/> instance.</returns>
    public static ApiErrorResponse FailureResult(string message, IDictionary<string, string[]>? errors) =>
        new() { Success = false, Message = message, ErrorCode = "VALIDATION_ERROR", Errors = errors };
}

