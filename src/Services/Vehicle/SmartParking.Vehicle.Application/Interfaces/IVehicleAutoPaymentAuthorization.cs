namespace SmartParking.Vehicle.Application.Interfaces;

/// <summary>Validates the owner's wallet and PIN before enabling Auto-pay.</summary>
public interface IVehicleAutoPaymentAuthorization
{
    /// <summary>Checks the owner's wallet eligibility and PIN.</summary>
    /// <param name="userId">Vehicle owner.</param>
    /// <param name="pin">Wallet PIN.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>An empty string when authorized, otherwise the reason for rejection.</returns>
    Task<string> AuthorizeAsync(Guid userId, string pin, CancellationToken cancellationToken);
}
