using MediatR;
using SmartParking.Session.Application.Common.Constants;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionAccessInfo;

namespace SmartParking.Session.Application.Features.Sessions.Commands.EnsureAccess;

/// <summary>
/// Command to verify that the caller may operate at a specific parking lot.
/// </summary>
public record EnsureLotAccessCommand(
    Guid? UserId,
    string? Role,
    Guid? LotId,
    bool LotIdRequired) : IRequest;

/// <summary>
/// Command to verify that the caller may read a specific parking session.
/// </summary>
public record EnsureSessionAccessCommand(
    Guid? UserId,
    string? Role,
    Guid SessionId) : IRequest;

/// <summary>
/// Evaluates parking lot operator authorization rules (Admin, Manager, Staff) via the Parking Lot gateway.
/// </summary>
public class EnsureLotAccessCommandHandler : IRequestHandler<EnsureLotAccessCommand>
{
    private readonly IParkingLotGrpcGateway _parkingLotGateway;

    public EnsureLotAccessCommandHandler(IParkingLotGrpcGateway parkingLotGateway)
    {
        _parkingLotGateway = parkingLotGateway;
    }

    public async Task Handle(EnsureLotAccessCommand request, CancellationToken cancellationToken)
    {
        if (!request.UserId.HasValue || string.IsNullOrEmpty(request.Role))
        {
            throw new UnauthorizedException("Người dùng chưa được xác thực danh tính.");
        }

        var userId = request.UserId.Value;
        var role = request.Role;

        if (SessionRoles.Is(role, SessionRoles.Admin))
        {
            return;
        }

        var isStaff = SessionRoles.Is(role, SessionRoles.Staff);
        var isManager = SessionRoles.Is(role, SessionRoles.Manager);
        if (!isStaff && !isManager)
        {
            throw new ForbiddenException(SessionMessages.Forbidden, ErrorCodes.Forbidden);
        }

        if (!request.LotId.HasValue || request.LotId.Value == Guid.Empty)
        {
            if (request.LotIdRequired)
            {
                throw new BadRequestException(SessionMessages.LotIdRequired, ErrorCodes.LotIdRequired);
            }

            throw new ForbiddenException(SessionMessages.StaffNotAssignedToLot, ErrorCodes.StaffNotAssignedToLot);
        }

        if (isStaff)
        {
            var check = await _parkingLotGateway.CheckStaffLotAssignmentAsync(userId, request.LotId.Value, cancellationToken);
            if (!check.IsAssigned)
            {
                throw new ForbiddenException(
                    string.IsNullOrWhiteSpace(check.Message) ? SessionMessages.StaffNotAssignedToLot : check.Message,
                    ErrorCodes.StaffNotAssignedToLot);
            }

            return;
        }

        var managerCheck = await _parkingLotGateway.CheckLotManagerAsync(userId, request.LotId.Value, cancellationToken);
        if (managerCheck?.IsManager != true)
        {
            throw new ForbiddenException(
                string.IsNullOrWhiteSpace(managerCheck?.Message) ? SessionMessages.LotNotManagedByUser : managerCheck.Message,
                ErrorCodes.LotNotManagedByUser);
        }
    }
}

/// <summary>
/// Evaluates session read authorization rules for Admin, Staff/Manager, and Vehicle Owners.
/// </summary>
public class EnsureSessionAccessCommandHandler : IRequestHandler<EnsureSessionAccessCommand>
{
    private readonly ISender _sender;

    public EnsureSessionAccessCommandHandler(ISender sender)
    {
        _sender = sender;
    }

    public async Task Handle(EnsureSessionAccessCommand request, CancellationToken cancellationToken)
    {
        if (!request.UserId.HasValue || string.IsNullOrEmpty(request.Role))
        {
            throw new UnauthorizedException("Người dùng chưa được xác thực danh tính.");
        }

        var userId = request.UserId.Value;
        var role = request.Role;

        if (SessionRoles.Is(role, SessionRoles.Admin))
        {
            return;
        }

        var isOperator = SessionRoles.Is(role, SessionRoles.Staff) || SessionRoles.Is(role, SessionRoles.Manager);
        var isCustomer = SessionRoles.Is(role, SessionRoles.User);
        if (!isOperator && !isCustomer)
        {
            throw new ForbiddenException(SessionMessages.Forbidden, ErrorCodes.Forbidden);
        }

        var access = await _sender.Send(new GetSessionAccessInfoQuery(request.SessionId), cancellationToken);

        if (isOperator)
        {
            await _sender.Send(
                new EnsureLotAccessCommand(userId, role, access.ParkingLotId, LotIdRequired: true),
                cancellationToken);
            return;
        }

        // 404 rather than 403 so a customer cannot learn which session IDs exist.
        if (access.OwnerUserId != userId)
        {
            throw new NotFoundException(SessionMessages.SessionDetailNotFound);
        }
    }
}

