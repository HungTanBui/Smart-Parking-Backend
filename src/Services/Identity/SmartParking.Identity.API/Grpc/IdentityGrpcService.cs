using SmartParking.Shared.Contracts.Auditing;
using Grpc.Core;
using MediatR;
using SmartParking.Identity.Application.Features.Users.Queries.GetUserBasicInfo;
using SmartParking.Shared.Grpc.Identity;

namespace SmartParking.Identity.API.Grpc;

/// <summary>
/// Service-to-service Identity API (internal network only, port 5101). Other services use it to show
/// who a user is (for example the staff on duty at a lot) without reading the Identity database.
/// </summary>
public class IdentityGrpcService : IdentityGrpc.IdentityGrpcBase
{
    private readonly ISender _sender;
    private readonly ILogger<IdentityGrpcService> _logger;

    /// <summary>Creates the service with the MediatR sender used to run the queries.</summary>
    public IdentityGrpcService(ISender sender, ILogger<IdentityGrpcService> logger)
    {
        _sender = sender;
        _logger = logger;
    }

    /// <summary>
    /// Returns the email, name, phone number, active flag, creation timestamp, and avatar URL of one user.
    /// Unknown or malformed ids fail with NotFound / InvalidArgument.
    /// </summary>
    /// <param name="request">The gRPC request containing the user ID.</param>
    /// <param name="context">The server call context.</param>
    /// <returns>The populated user profile gRPC response.</returns>
    public override async Task<GetUserByIdResponse> GetUserById(GetUserByIdRequest request, ServerCallContext context)
    {
        if (!Guid.TryParse(request.UserId, out var userId) || userId == Guid.Empty)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "user_id must be a non-empty GUID."));
        }

        var user = await _sender.Send(new GetUserBasicInfoQuery(userId), context.CancellationToken);
        if (user == null)
        {
            _logger.LogInformation("gRPC GetUserById: user {UserId} not found", userId);
            throw new RpcException(new Status(StatusCode.NotFound, $"User '{userId}' not found."));
        }

        return ToGrpcResponse(user, includeEmail: true);
    }

    /// <summary>
    /// Tra cứu người dùng qua số điện thoại phục vụ tính năng chuyển tiền ví nội bộ.
    /// </summary>
    /// <param name="request">The gRPC request containing the phone number.</param>
    /// <param name="context">The server call context.</param>
    /// <returns>The populated user profile gRPC response.</returns>
    public override async Task<GetUserByIdResponse> GetUserByPhone(GetUserByPhoneRequest request, ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.PhoneNumber))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "phone_number must not be empty."));
        }

        var user = await _sender.Send(new GetUserByPhoneQuery(request.PhoneNumber.Trim()), context.CancellationToken);
        if (user == null)
        {
            _logger.LogInformation("gRPC GetUserByPhone: phone {Phone} not found", PiiMask.Phone(request.PhoneNumber));
            throw new RpcException(new Status(StatusCode.NotFound, $"User with phone '{request.PhoneNumber}' not found."));
        }

        return ToGrpcResponse(user, includeEmail: false);
    }

    /// <summary>
    /// Looks up a registered user by email for vehicle access sharing (BR-VEH-03).
    /// Returns 404 NotFound if the user does not exist in Identity database.
    /// </summary>
    /// <param name="request">The gRPC request containing target email.</param>
    /// <param name="context">The server call context.</param>
    /// <returns>The user details.</returns>
    public override async Task<GetUserByIdResponse> GetUserByEmail(GetUserByEmailRequest request, ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.Email))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "email must not be empty."));
        }

        var user = await _sender.Send(new GetUserByEmailQuery(request.Email.Trim()), context.CancellationToken);
        if (user == null)
        {
            _logger.LogInformation("gRPC GetUserByEmail: email {Email} not found", PiiMask.Email(request.Email));
            throw new RpcException(new Status(StatusCode.NotFound, $"User with email '{request.Email}' not found."));
        }

        return ToGrpcResponse(user, includeEmail: true);
    }

    /// <summary>
    /// Maps an application <see cref="UserBasicInfo"/> record to the protobuf <see cref="GetUserByIdResponse"/> message.
    /// </summary>
    /// <param name="user">The user basic info returned by the query handler.</param>
    /// <param name="includeEmail">Whether the email field should be included in the response.</param>
    /// <returns>The populated gRPC response message.</returns>
    private static GetUserByIdResponse ToGrpcResponse(UserBasicInfo user, bool includeEmail) => new()
    {
        UserId = user.UserId.ToString(),
        Email = includeEmail ? user.Email : string.Empty,
        FullName = user.FullName,
        PhoneNumber = user.PhoneNumber ?? string.Empty,
        IsActive = user.IsActive,
        Role = user.Role,
        CreatedAtUtc = user.CreatedAt.HasValue
            ? DateTime.SpecifyKind(user.CreatedAt.Value, DateTimeKind.Utc).ToString("O")
            : string.Empty,
        AvatarUrl = user.AvatarUrl ?? string.Empty
    };

    /// <summary>
    /// Lists every Staff account that is not locked (name and phone only, no email), sorted by name.
    /// Parking uses it to offer lot owners the staff they can assign.
    /// </summary>
    public override async Task<ListActiveStaffResponse> ListActiveStaff(ListActiveStaffRequest request, ServerCallContext context)
    {
        var staff = await _sender.Send(new ListActiveStaffQuery(), context.CancellationToken);

        var response = new ListActiveStaffResponse();
        response.Staff.AddRange(staff
            .Select(s => new StaffSummary
            {
                UserId = s.UserId.ToString(),
                FullName = s.FullName,
                PhoneNumber = s.PhoneNumber ?? string.Empty
            }));
        return response;
    }
}
