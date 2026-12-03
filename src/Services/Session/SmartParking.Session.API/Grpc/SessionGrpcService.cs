using System.Globalization;
using Grpc.Core;
using MediatR;
using SmartParking.Session.Application.Features.Sessions.Queries.GetActiveSessionByUser;
using SmartParking.Session.Application.Features.Sessions.Queries.GetSessionForGrpc;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Shared.Grpc.Session;

namespace SmartParking.Session.API.Grpc;

/// <summary>
/// gRPC service exposing parking session queries for other internal microservices.
/// </summary>
public class SessionGrpcService : SessionGrpc.SessionGrpcBase
{
    private readonly ISender _sender;
    private readonly IParkingSessionRepository? _sessionRepository;
    private readonly IUnitOfWork? _unitOfWork;

    /// <summary>
    /// Initializes a new instance of the <see cref="SessionGrpcService"/> class.
    /// </summary>
    /// <param name="sender">The MediatR sender.</param>
    /// <param name="sessionRepository">Optional parking session repository for completed-session and extension queries.</param>
    /// <param name="unitOfWork">Optional unit of work for persisting reservation extensions.</param>
    public SessionGrpcService(
        ISender sender,
        IParkingSessionRepository? sessionRepository = null,
        IUnitOfWork? unitOfWork = null)
    {
        _sender = sender;
        _sessionRepository = sessionRepository;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Retrieves parking session details by session ID via gRPC.
    /// </summary>
    /// <param name="request">The gRPC request containing SessionId.</param>
    /// <param name="context">The gRPC server call context.</param>
    /// <returns>A <see cref="GetSessionByIdResponse"/> with session details.</returns>
    public override async Task<GetSessionByIdResponse> GetSessionById(
        GetSessionByIdRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.SessionId, out var sessionId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid session ID."));
        }

        var session = await _sender.Send(new GetSessionForGrpcQuery(sessionId), context.CancellationToken)
            ?? throw new RpcException(new Status(StatusCode.NotFound, "Parking session not found."));

        return MapToProto(session);
    }

    /// <summary>
    /// Retrieves the most recent active booking/session for a specific user via gRPC; NotFound when none is active.
    /// </summary>
    /// <param name="request">The gRPC request containing UserId.</param>
    /// <param name="context">The gRPC server call context.</param>
    /// <returns>A <see cref="GetSessionByIdResponse"/> with active session details.</returns>
    public override async Task<GetSessionByIdResponse> GetActiveSessionByUser(
        GetActiveSessionByUserRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.UserId, out var userId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid user ID."));
        }

        var active = await _sender.Send(new GetActiveSessionByUserQuery(userId), context.CancellationToken)
            ?? throw new RpcException(new Status(StatusCode.NotFound, "No active parking session found for user."));

        return MapToProto(active);
    }

    /// <summary>
    /// Checks whether an active parking session exists for the given license plate.
    /// </summary>
    public override async Task<HasActiveSessionByPlateResponse> HasActiveSessionByPlate(
        HasActiveSessionByPlateRequest request,
        ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.PlateNumber))
        {
            return new HasActiveSessionByPlateResponse { HasActiveSession = false };
        }

        var hasActive = await _sender.Send(new HasActiveSessionByPlateQuery(request.PlateNumber), context.CancellationToken);
        var reservationId = hasActive
            ? await _sender.Send(new GetActiveSessionReservationByPlateQuery(request.PlateNumber), context.CancellationToken)
            : null;
        return new HasActiveSessionByPlateResponse
        {
            HasActiveSession = hasActive,
            ReservationId = reservationId?.ToString() ?? string.Empty
        };
    }

    /// <summary>
    /// Checks active parking sessions for a batch of license plates in a single database query.
    /// </summary>
    /// <param name="request">The gRPC request containing multiple plate numbers.</param>
    /// <param name="context">The gRPC server call context.</param>
    /// <returns>A <see cref="GetActiveSessionsByPlatesResponse"/> containing active status for matched plates.</returns>
    public override async Task<GetActiveSessionsByPlatesResponse> GetActiveSessionsByPlates(
        GetActiveSessionsByPlatesRequest request,
        ServerCallContext context)
    {
        var response = new GetActiveSessionsByPlatesResponse();
        if (request.PlateNumbers.Count == 0)
        {
            return response;
        }

        var activeByPlate = await _sender.Send(
            new GetActiveSessionsByPlatesQuery(request.PlateNumbers),
            context.CancellationToken);

        foreach (var (normalizedPlate, reservationId) in activeByPlate)
        {
            response.Items.Add(new ActiveSessionPlateStatus
            {
                PlateNumber = normalizedPlate,
                HasActiveSession = true,
                ReservationId = reservationId?.ToString() ?? string.Empty
            });
        }

        return response;
    }

    /// <summary>
    /// Maps a <see cref="SessionGrpcDto"/> to its gRPC proto response.
    /// </summary>
    /// <param name="session">The parking session DTO.</param>
    /// <returns>A mapped <see cref="GetSessionByIdResponse"/>.</returns>
    private static GetSessionByIdResponse MapToProto(SessionGrpcDto session) =>
        new()
        {
            SessionId = session.SessionId.ToString(),
            UserId = session.OwnerUserId?.ToString() ?? string.Empty,
            ParkingLotId = session.ParkingLotId.ToString(),
            SlotId = session.SlotCode,
            VehicleId = session.VehicleIdentifier,
            Status = session.Status,
            CheckInTime = session.EntryTimeUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            CheckOutTime = session.ExitTimeUtc.HasValue ? session.ExitTimeUtc.Value.ToString("yyyy-MM-ddTHH:mm:ss.fffZ") : string.Empty,
            Fee = session.TotalFeeVnd,
            CheckoutPaymentPending = session.CheckoutPaymentPending
        };

    /// <summary>
    /// Returns all distinct session IDs and vehicle/entry metadata belonging to a parking lot for payment revenue attribution.
    /// </summary>
    /// <param name="request">Lot identifier request.</param>
    /// <param name="context">gRPC server call context.</param>
    /// <returns>Session IDs and enriched metadata associated with the parking lot.</returns>
    public override async Task<GetLotSessionIdsResponse> GetLotSessionIds(
        GetLotSessionIdsRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ParkingLotId, out var lotId))
        {
            return new GetLotSessionIdsResponse();
        }

        var items = await _sender.Send(new GetLotSessionIdsForGrpcQuery(lotId), context.CancellationToken);
        var response = new GetLotSessionIdsResponse();
        foreach (var item in items)
        {
            response.SessionIds.Add(item.SessionId);
            response.Items.Add(new LotSessionDetail
            {
                SessionId = item.SessionId,
                LicensePlate = item.LicensePlate,
                VehicleType = item.VehicleType,
                BodyType = item.BodyType,
                EntryAutoAccepted = item.EntryAutoAccepted,
                HasReservation = item.HasReservation
            });
        }

        return response;
    }

    /// <summary>
    /// Retrieves completed, reconciled parking sessions with positive fees and registered owners within an exit-time window.
    /// </summary>
    /// <param name="request">The gRPC request containing UTC bounds and item limit.</param>
    /// <param name="context">The gRPC server call context.</param>
    /// <returns>A <see cref="GetCompletedSessionsWithFeeResponse"/> containing matching sessions.</returns>
    public override async Task<GetCompletedSessionsWithFeeResponse> GetCompletedSessionsWithFee(
        GetCompletedSessionsWithFeeRequest request,
        ServerCallContext context)
    {
        if (_sessionRepository == null)
        {
            throw new RpcException(new Status(StatusCode.Internal, "Session repository is not configured."));
        }

        var afterUtc = ParseUtcTimestamp(request.CompletedAfterUtc, DateTime.MinValue, nameof(request.CompletedAfterUtc));
        var beforeUtc = ParseUtcTimestamp(request.CompletedBeforeUtc, DateTime.MaxValue, nameof(request.CompletedBeforeUtc));
        var limit = request.Limit <= 0 ? 200 : Math.Clamp(request.Limit, 1, 500);

        var sessions = await _sessionRepository.GetCompletedWithFeeAsync(afterUtc, beforeUtc, limit, context.CancellationToken);

        var response = new GetCompletedSessionsWithFeeResponse();
        foreach (var session in sessions)
        {
            response.Items.Add(new CompletedSessionWithFeeItem
            {
                SessionId = session.Id.ToString(),
                SessionCode = session.SessionCode,
                ParkingLotId = session.ParkingLotId.ToString(),
                OwnerUserId = session.OwnerUserId?.ToString() ?? string.Empty,
                ExitTimeUtc = (session.ExitTimeUtc ?? session.EntryTimeUtc).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture),
                TotalFeeVnd = session.TotalFeeVnd
            });
        }

        return response;
    }

    /// <summary>
    /// Updates the booked end time of the active parking session linked to a reservation after an extension.
    /// </summary>
    /// <param name="request">The gRPC request containing reservation ID and new UTC end timestamp.</param>
    /// <param name="context">The gRPC server call context.</param>
    /// <returns>An <see cref="UpdateBookedEndTimeResponse"/> indicating whether the session was found and updated.</returns>
    public override async Task<UpdateBookedEndTimeResponse> UpdateBookedEndTime(
        UpdateBookedEndTimeRequest request,
        ServerCallContext context)
    {
        if (!Guid.TryParse(request.ReservationId, out var reservationId) || reservationId == Guid.Empty)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid reservation ID."));
        }

        if (string.IsNullOrWhiteSpace(request.NewEndTimeUtc))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "NewEndTimeUtc is required."));
        }

        var newEndUtc = ParseUtcTimestamp(request.NewEndTimeUtc, DateTime.MinValue, nameof(request.NewEndTimeUtc));

        if (_sessionRepository == null || _unitOfWork == null)
        {
            throw new RpcException(new Status(StatusCode.Internal, "Session repository or unit of work is not configured."));
        }

        var session = await _sessionRepository.GetActiveByReservationIdAsync(reservationId, context.CancellationToken);
        if (session == null)
        {
            return new UpdateBookedEndTimeResponse
            {
                Success = true,
                SessionFound = false,
                Message = "No active session linked to this reservation."
            };
        }

        try
        {
            session.ExtendBookedEnd(newEndUtc);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return new UpdateBookedEndTimeResponse
            {
                Success = false,
                SessionFound = true,
                Message = ex.Message
            };
        }

        await _sessionRepository.UpdateAsync(session, context.CancellationToken);
        await _unitOfWork.SaveChangesAsync(context.CancellationToken);

        return new UpdateBookedEndTimeResponse
        {
            Success = true,
            SessionFound = true,
            Message = "Booked end time updated."
        };
    }

    /// <summary>
    /// Parses an optional ISO-8601 UTC timestamp string or throws <see cref="RpcException"/> when malformed.
    /// </summary>
    /// <param name="value">Input timestamp string.</param>
    /// <param name="fallbackUtc">Default UTC value when <paramref name="value"/> is blank.</param>
    /// <param name="fieldName">Request field name for error details.</param>
    /// <returns>Parsed UTC <see cref="DateTime"/>.</returns>
    private static DateTime ParseUtcTimestamp(string? value, DateTime fallbackUtc, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return DateTime.SpecifyKind(fallbackUtc, DateTimeKind.Utc);
        }

        if (!DateTime.TryParse(
                value,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out var parsed))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, $"Invalid {fieldName} timestamp."));
        }

        return DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
    }
}
