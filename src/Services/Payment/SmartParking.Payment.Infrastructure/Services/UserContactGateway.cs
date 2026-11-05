using Grpc.Core;
using Microsoft.Extensions.Logging;
using SmartParking.Payment.Application.Common.Interfaces;
using SmartParking.Shared.Grpc.Identity;

namespace SmartParking.Payment.Infrastructure.Services;

/// <summary>
/// Gateway giao tiếp với Identity Service qua gRPC để lấy thông tin liên lạc (Email, Số điện thoại) của người dùng.
/// </summary>
public class UserContactGateway : IUserContactGateway
{
    private readonly IdentityGrpc.IdentityGrpcClient _identityClient;
    private readonly ILogger<UserContactGateway> _logger;

    public UserContactGateway(
        IdentityGrpc.IdentityGrpcClient identityClient,
        ILogger<UserContactGateway> logger)
    {
        _identityClient = identityClient;
        _logger = logger;
    }

    public async Task<UserContactInfo?> GetUserContactAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        try
        {
            var request = new GetUserByIdRequest { UserId = userId.ToString() };
            var response = await _identityClient.GetUserByIdAsync(request, cancellationToken: cancellationToken);

            return new UserContactInfo(
                UserId: userId,
                Email: response.Email,
                PhoneNumber: response.PhoneNumber,
                FullName: response.FullName);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            _logger.LogWarning("Không tìm thấy thông tin người dùng {UserId} trên Identity Service qua gRPC.", userId);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Lỗi khi gọi Identity gRPC GetUserById cho người dùng {UserId}.", userId);
            return null;
        }
    }

    public async Task<UserContactInfo?> GetUserByPhoneAsync(string phoneNumber, CancellationToken cancellationToken = default)
    {
        try
        {
            var request = new GetUserByPhoneRequest { PhoneNumber = phoneNumber.Trim() };
            var response = await _identityClient.GetUserByPhoneAsync(request, cancellationToken: cancellationToken);

            return new UserContactInfo(
                UserId: Guid.Parse(response.UserId),
                Email: response.Email,
                PhoneNumber: response.PhoneNumber,
                FullName: response.FullName);
        }
        catch (RpcException ex) when (ex.StatusCode == StatusCode.NotFound)
        {
            _logger.LogInformation("Không tìm thấy người dùng có SĐT {PhoneNumber} trên Identity qua gRPC.", phoneNumber);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Lỗi khi gọi Identity gRPC GetUserByPhone cho SĐT {PhoneNumber}.", phoneNumber);
            return null;
        }
    }
}
