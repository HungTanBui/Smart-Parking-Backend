using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Booking.Application.Interfaces;
using SmartParking.Shared.Grpc.Identity;

namespace SmartParking.Booking.Infrastructure.GrpcClients;

/// <summary>
/// Queries Identity Service over gRPC to retrieve customer contact details for reservation detail dialogs.
/// </summary>
public sealed class IdentityCustomerProfileGrpcClient : ICustomerProfileClient
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(3);

    private readonly IdentityGrpc.IdentityGrpcClient _client;
    private readonly ILogger<IdentityCustomerProfileGrpcClient> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="IdentityCustomerProfileGrpcClient"/>.
    /// </summary>
    /// <param name="client">Identity gRPC client.</param>
    /// <param name="logger">Logger for transient lookup failures.</param>
    public IdentityCustomerProfileGrpcClient(
        IdentityGrpc.IdentityGrpcClient client,
        ILogger<IdentityCustomerProfileGrpcClient> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<CustomerProfileInfo?> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
        {
            return null;
        }

        try
        {
            var response = await _client.GetUserByIdAsync(
                new GetUserByIdRequest { UserId = userId.ToString() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: cancellationToken);

            var fullName = string.IsNullOrWhiteSpace(response.FullName) ? null : response.FullName.Trim();
            var phone = string.IsNullOrWhiteSpace(response.PhoneNumber) ? null : response.PhoneNumber.Trim();
            var email = string.IsNullOrWhiteSpace(response.Email) ? null : response.Email.Trim();

            if (fullName == null && phone == null && email == null)
            {
                return null;
            }

            return new CustomerProfileInfo(userId, fullName, phone, email);
        }
        catch (RpcException ex) when (ex.StatusCode is StatusCode.NotFound or StatusCode.InvalidArgument)
        {
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "IdentityGrpc.GetUserById failed for UserId={UserId}.", userId);
            return null;
        }
    }
}
