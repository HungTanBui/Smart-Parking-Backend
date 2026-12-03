using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Shared.Grpc.Identity;
using SmartParking.Vehicle.Application.Interfaces;

namespace SmartParking.Vehicle.Infrastructure.Services;

/// <summary>
/// Looks up users in the Identity microservice via internal gRPC (:5101).
/// </summary>
public class IdentityUserLookupService : IUserLookupService
{
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(3);
    private readonly IdentityGrpc.IdentityGrpcClient _client;
    private readonly ILogger<IdentityUserLookupService> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="IdentityUserLookupService"/>.
    /// </summary>
    /// <param name="client">The Identity gRPC client.</param>
    /// <param name="logger">The logger instance.</param>
    public IdentityUserLookupService(IdentityGrpc.IdentityGrpcClient client, ILogger<IdentityUserLookupService> logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<UserLookupResult?> FindUserByEmailAsync(string email, CancellationToken ct = default)
    {
        try
        {
            var response = await _client.GetUserByEmailAsync(
                new GetUserByEmailRequest { Email = email.Trim() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: ct);

            return new UserLookupResult(
                Guid.Parse(response.UserId),
                response.Email,
                response.FullName,
                string.IsNullOrEmpty(response.PhoneNumber) ? null : response.PhoneNumber,
                response.IsActive,
                response.Role);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            _logger.LogInformation("Identity user with email {Email} not found.", email);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to lookup user by email {Email} via gRPC.", email);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<UserLookupResult?> FindUserByIdAsync(Guid userId, CancellationToken ct = default)
    {
        try
        {
            var response = await _client.GetUserByIdAsync(
                new GetUserByIdRequest { UserId = userId.ToString() },
                deadline: DateTime.UtcNow.Add(CallTimeout),
                cancellationToken: ct);

            return new UserLookupResult(
                Guid.Parse(response.UserId),
                response.Email,
                response.FullName,
                string.IsNullOrEmpty(response.PhoneNumber) ? null : response.PhoneNumber,
                response.IsActive,
                response.Role);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            _logger.LogInformation("Identity user with ID {UserId} not found.", userId);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to lookup user by ID {UserId} via gRPC.", userId);
            throw;
        }
    }
}

