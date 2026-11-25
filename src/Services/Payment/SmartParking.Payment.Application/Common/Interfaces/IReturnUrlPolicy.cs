namespace SmartParking.Payment.Application.Common.Interfaces;

/// <summary>
/// Decides whether a client-supplied return/cancel URL may be sent to a payment gateway.
/// </summary>
public interface IReturnUrlPolicy
{
    /// <summary>
    /// Returns true when the URL is empty (the configured default is used) or its origin is allowed.
    /// </summary>
    /// <param name="url">The client-supplied URL.</param>
    /// <returns>True when the URL may be used.</returns>
    bool IsAllowed(string? url);
}
