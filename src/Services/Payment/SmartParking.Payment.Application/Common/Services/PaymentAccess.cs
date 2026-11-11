using SmartParking.Payment.Domain.Entities;

namespace SmartParking.Payment.Application.Common.Services;

/// <summary>
/// Ownership rule for reading payment transactions.
/// </summary>
public static class PaymentAccess
{
    /// <summary>
    /// Returns true when the transaction exists and the caller is its owner or an administrator.
    /// Callers that fail this check get the same "not found" answer, so ids cannot be probed.
    /// </summary>
    /// <param name="transaction">The transaction, or null when not found.</param>
    /// <param name="requesterId">The authenticated caller.</param>
    /// <param name="isAdmin">True when the caller is an administrator.</param>
    /// <returns>True when the caller may view the transaction.</returns>
    public static bool CanView(PaymentTransaction? transaction, Guid? requesterId, bool isAdmin)
    {
        if (transaction == null)
        {
            return false;
        }

        if (isAdmin)
        {
            return true;
        }

        return requesterId.HasValue && transaction.UserId.HasValue && transaction.UserId.Value == requesterId.Value;
    }
}
