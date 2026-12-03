using Grpc.Core;
using SmartParking.Notification.Application.Features.Email;
using SmartParking.Shared.Grpc.Identity;

namespace SmartParking.Notification.Infrastructure.Identity;

/// <summary>
/// Reads the recipient's email and name from Identity over gRPC (:5101).
/// </summary>
public class IdentityRecipientDirectory : IRecipientDirectory
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(3);
    private readonly IdentityGrpc.IdentityGrpcClient _client;

    /// <summary>
    /// Creates the directory.
    /// </summary>
    /// <param name="client">Identity gRPC client.</param>
    public IdentityRecipientDirectory(IdentityGrpc.IdentityGrpcClient client) => _client = client;

    /// <summary>
    /// Gets the recipient; NotFound becomes null, other failures throw.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The recipient or null.</returns>
    public async Task<EmailRecipient?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        try
        {
            var user = await _client.GetUserByIdAsync(
                new GetUserByIdRequest { UserId = userId.ToString() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);
            return new EmailRecipient(user.Email, user.FullName, user.IsActive);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            return null;
        }
    }
}
