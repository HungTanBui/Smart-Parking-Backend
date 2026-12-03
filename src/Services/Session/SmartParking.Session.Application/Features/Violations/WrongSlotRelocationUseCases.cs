using FluentValidation;
using MediatR;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;
using SmartParking.Shared.Contracts.Auditing;

namespace SmartParking.Session.Application.Features.Violations;

// ── Report Wrong-Slot and Release Assignment ────────────────────────

/// <summary>Reports a vehicle parked in the wrong slot and releases the original assignment.</summary>
/// <param name="ParkingLotId">Parking lot identifier.</param>
/// <param name="MisplacedSlotCode">Slot code where the vehicle was found parked.</param>
/// <param name="LicensePlate">License plate of the misplaced vehicle.</param>
/// <param name="StaffUserId">Authenticated staff user identifier.</param>
/// <param name="StaffName">Optional staff display name.</param>
/// <param name="Notes">Optional staff notes.</param>
/// <param name="ExpectedSessionId">Session shown to staff before confirmation.</param>
/// <param name="ExpectedSlotCode">Assigned slot shown to staff before confirmation.</param>
public sealed record ReportWrongSlotCommand(
    Guid ParkingLotId,
    string MisplacedSlotCode,
    string LicensePlate,
    Guid StaffUserId,
    string? StaffName,
    string? Notes = null,
    Guid? ExpectedSessionId = null,
    string? ExpectedSlotCode = null) : IRequest<SlotViolationDto>;

/// <summary>Validates <see cref="ReportWrongSlotCommand"/>.</summary>
public sealed class ReportWrongSlotCommandValidator : AbstractValidator<ReportWrongSlotCommand>
{
    /// <summary>Initializes validation rules for reporting a wrong-slot vehicle.</summary>
    public ReportWrongSlotCommandValidator()
    {
        RuleFor(x => x.ParkingLotId)
            .NotEmpty().WithMessage("Vui lòng chọn bãi đỗ xe.");
        RuleFor(x => x.MisplacedSlotCode)
            .NotEmpty().WithMessage("Vui lòng nhập mã ô đỗ bị đậu sai.")
            .MaximumLength(32).WithMessage("Mã ô đỗ tối đa 32 ký tự.");
        RuleFor(x => x.LicensePlate)
            .NotEmpty().WithMessage("Vui lòng nhập biển số xe đậu sai.")
            .MaximumLength(20).WithMessage("Biển số xe tối đa 20 ký tự.");
        RuleFor(x => x.Notes)
            .MaximumLength(500).WithMessage("Ghi chú tối đa 500 ký tự.");
    }
}

/// <summary>Handles <see cref="ReportWrongSlotCommand"/> and resumes staged releases after transient failures.</summary>
public sealed class ReportWrongSlotCommandHandler : IRequestHandler<ReportWrongSlotCommand, SlotViolationDto>
{
    private readonly IParkingSessionRepository _sessionRepository;
    private readonly ISlotViolationRepository _violationRepository;
    private readonly IParkingLotGrpcGateway _parkingLotGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAuditTrail? _auditTrail;
    private readonly INotificationSender? _notificationSender;
    private readonly IPrepaidBookingLookup? _bookings;

    /// <summary>Initializes a new instance of <see cref="ReportWrongSlotCommandHandler"/>.</summary>
    /// <param name="sessionRepository">Active session storage.</param>
    /// <param name="violationRepository">Violation storage.</param>
    /// <param name="parkingLotGateway">Parking slot validation and release.</param>
    /// <param name="unitOfWork">Session persistence transaction boundary.</param>
    /// <param name="auditTrail">Optional audit sink.</param>
    /// <param name="notificationSender">Optional notification sender.</param>
    /// <param name="bookings">Lookup for the session's fixed-slot rights.</param>
    public ReportWrongSlotCommandHandler(
        IParkingSessionRepository sessionRepository,
        ISlotViolationRepository violationRepository,
        IParkingLotGrpcGateway parkingLotGateway,
        IUnitOfWork unitOfWork,
        IAuditTrail? auditTrail = null,
        INotificationSender? notificationSender = null,
        IPrepaidBookingLookup? bookings = null)
    {
        _sessionRepository = sessionRepository;
        _violationRepository = violationRepository;
        _parkingLotGateway = parkingLotGateway;
        _unitOfWork = unitOfWork;
        _auditTrail = auditTrail;
        _notificationSender = notificationSender;
        _bookings = bookings;
    }

    /// <summary>
    /// Matches the active session by plate, stages the operation, releases the assigned slot and records the violation.
    /// </summary>
    /// <param name="request">Wrong-slot report command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The recorded violation after Parking confirms the slot release.</returns>
    public async Task<SlotViolationDto> Handle(ReportWrongSlotCommand request, CancellationToken cancellationToken)
    {
        var normalizedPlate = LicensePlateNormalizer.Normalize(request.LicensePlate);
        var formattedPlate = LicensePlateNormalizer.FormatDisplay(request.LicensePlate);
        var misplacedCode = request.MisplacedSlotCode.Trim().ToUpperInvariant();

        var session = await _sessionRepository.GetActiveByNormalizedPlateAsync(
            normalizedPlate,
            request.ParkingLotId,
            cancellationToken);

        if (session == null)
        {
            throw new NotFoundException($"Không tìm thấy phiên gửi xe đang hoạt động cho biển số {formattedPlate} tại bãi này.");
        }

        if (request.ExpectedSessionId != session.Id || string.IsNullOrWhiteSpace(request.ExpectedSlotCode))
            throw new ConflictException("Vui lòng tra cứu và xác nhận lại lượt gửi xe trước khi gỡ ô.");

        var records = await _violationRepository.ListBySessionAsync(session.Id, cancellationToken);
        var existing = records?.FirstOrDefault(item =>
            item.Status is ViolationRelocationStatus.PendingSlotRelease or ViolationRelocationStatus.Penalized);
        if (existing != null && (!existing.MisplacedSlotCode.Equals(misplacedCode, StringComparison.OrdinalIgnoreCase) ||
            !existing.OriginalSlotCode.Equals(request.ExpectedSlotCode.Trim(), StringComparison.OrdinalIgnoreCase)))
            throw new ConflictException("Lượt gửi xe đã có yêu cầu xử lý đậu sai ô khác.");
        if (existing?.Status == ViolationRelocationStatus.Penalized)
            return SlotViolationDto.From(existing) with { SessionCode = session.SessionCode };

        if (!session.SlotCode.Equals(request.ExpectedSlotCode.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new ConflictException("Ô đang gán đã thay đổi. Vui lòng tra cứu lại lượt gửi xe.");
        if (session.SlotCode.Equals(misplacedCode, StringComparison.OrdinalIgnoreCase))
            throw new BadRequestException($"Xe {formattedPlate} đang đỗ đúng ô được chỉ định ({session.SlotCode}).");
        if (await _violationRepository.HasPendingRelocationForSessionAsync(session.Id, cancellationToken))
            throw new ConflictException($"Phiên {session.SessionCode} đang có yêu cầu di dời chờ xác nhận.");

        SlotViolationRecord record;
        if (existing == null)
        {
            if (session.ReservationId is { } bookingId && _bookings != null)
            {
                var booking = await _bookings.LookupByReservationIdAsync(bookingId, cancellationToken);
                if (booking == null || booking.Status == PrepaidLookupStatus.ServiceUnavailable)
                    throw new ServiceUnavailableException("Chưa thể kiểm tra quyền sử dụng ô đã đặt.");
                if (booking.Booking is { IsMonthly: true } pass && pass.SlotId == session.SlotId)
                    throw new ConflictException("Ô này đang được giữ theo gói tháng cố định.");
            }

            var validation = await _parkingLotGateway.ReleaseWrongSlotAsync(request.ParkingLotId,
                session.SlotId, misplacedCode, formattedPlate, null, cancellationToken);
            if (!validation.Success || validation.MisplacedSlotId is not { } misplacedId)
                throw new ConflictException(validation.Message);

            record = SlotViolationRecord.CreatePending(request.ParkingLotId, session.Id, formattedPlate,
                normalizedPlate, session.SlotId, session.SlotCode, misplacedId, misplacedCode,
                Guid.Empty, string.Empty, request.StaffUserId, request.StaffName, request.Notes);
            record.StageSlotRelease();
            // Updating the session advances its row version and serializes intent with check-out.
            await _sessionRepository.UpdateAsync(session, cancellationToken);
            await _violationRepository.AddAsync(record, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
        }
        else
        {
            record = await _violationRepository.GetByIdAsync(existing.Id, cancellationToken)
                ?? throw new ConflictException("Không còn yêu cầu gỡ ô.");
            if (record.Status == ViolationRelocationStatus.Penalized)
                return SlotViolationDto.From(record) with { SessionCode = session.SessionCode };
            if (record.Status != ViolationRelocationStatus.PendingSlotRelease)
                throw new ConflictException("Yêu cầu gỡ ô đã kết thúc. Vui lòng tra cứu lại.");
        }

        var release = await _parkingLotGateway.ReleaseWrongSlotAsync(record.ParkingLotId,
            record.OriginalSlotId, record.MisplacedSlotCode, record.LicensePlate, record.Id, cancellationToken);
        record.FinishSlotRelease(release.Success);
        if (!release.Success)
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            throw new ConflictException(release.Message);
        }

        session.ReleaseWrongSlotAssignment(record.ReportedAtUtc);
        await _sessionRepository.UpdateAsync(session, cancellationToken);
        _auditTrail?.Record(new AuditEntry(AuditModules.Session, AuditActions.SessionWrongSlotReport,
            nameof(SlotViolationRecord), record.Id.ToString())
        {
            LotId = request.ParkingLotId,
            Reason = "WrongSlotReleased",
            Before = new { record.OriginalSlotCode, record.MisplacedSlotCode },
            After = new { status = record.Status.ToString(), session.Id }
        });
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        if (_notificationSender != null)
        {
            if (SessionNotifications.WrongSlotReported(
                    session,
                    record.OriginalSlotCode,
                    record.MisplacedSlotCode,
                    record.ReportedAtUtc,
                    record.Id) is { } driverNotice)
            {
                await _notificationSender.SendAsync(driverNotice, cancellationToken);
            }
        }

        return SlotViolationDto.From(record) with { SessionCode = session.SessionCode };
    }
}

// ── Step 2: Confirm Physical Relocation ──────────────────────────────────

/// <summary>Confirms that staff physically moved the wrong-slot vehicle into its assigned penalty-zone slot.</summary>
/// <param name="ViolationId">Violation record identifier.</param>
/// <param name="StaffUserId">Authenticated staff user identifier.</param>
/// <param name="StaffName">Optional staff display name.</param>
/// <param name="Notes">Optional relocation completion notes.</param>
public sealed record ConfirmRelocationCommand(
    Guid ViolationId,
    Guid StaffUserId,
    string? StaffName,
    string? Notes = null) : IRequest<SlotViolationDto>;

/// <summary>Handles <see cref="ConfirmRelocationCommand"/>.</summary>
public sealed class ConfirmRelocationCommandHandler : IRequestHandler<ConfirmRelocationCommand, SlotViolationDto>
{
    private readonly ISlotViolationRepository _violationRepository;
    private readonly IParkingSessionRepository _sessionRepository;
    private readonly IParkingLotGrpcGateway _parkingLotGateway;
    private readonly INotificationSender _notificationSender;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAuditTrail? _auditTrail;

    /// <summary>Initializes a new instance of <see cref="ConfirmRelocationCommandHandler"/>.</summary>
    public ConfirmRelocationCommandHandler(
        ISlotViolationRepository violationRepository,
        IParkingSessionRepository sessionRepository,
        IParkingLotGrpcGateway parkingLotGateway,
        INotificationSender notificationSender,
        IUnitOfWork unitOfWork,
        IAuditTrail? auditTrail = null)
    {
        _violationRepository = violationRepository;
        _sessionRepository = sessionRepository;
        _parkingLotGateway = parkingLotGateway;
        _notificationSender = notificationSender;
        _unitOfWork = unitOfWork;
        _auditTrail = auditTrail;
    }

    /// <summary>
    /// Completes slot updates in Parking via gRPC, updates the session slot, marks the violation relocated, and notifies the owner.
    /// </summary>
    /// <param name="request">Confirmation command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated <see cref="SlotViolationDto"/>.</returns>
    public async Task<SlotViolationDto> Handle(ConfirmRelocationCommand request, CancellationToken cancellationToken)
    {
        var record = await _violationRepository.GetByIdAsync(request.ViolationId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy hồ sơ vi phạm đậu sai vị trí.");

        if (record.Status != ViolationRelocationStatus.PendingRelocation)
        {
            throw new ConflictException("Hồ sơ vi phạm này đã được xử lý hoặc đã hủy trước đó.");
        }

        var session = await _sessionRepository.GetByIdAsync(record.SessionId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy phiên gửi xe liên kết.");

        if (session.Status != ParkingSessionStatus.Active)
        {
            throw new ConflictException("Phiên gửi xe đã kết thúc, không thể xác nhận di dời.");
        }

        var completeResult = await _parkingLotGateway.CompleteRelocationAsync(
            record.ParkingLotId,
            record.OriginalSlotId,
            record.TargetPenaltySlotId,
            record.MisplacedSlotId,
            record.LicensePlate,
            session.Id,
            cancellationToken);

        if (!completeResult.Success)
        {
            throw new BadRequestException(completeResult.Message);
        }

        session.RelocateToPenaltySlot(record.TargetPenaltySlotId, record.TargetPenaltySlotCode);
        record.MarkRelocated(request.StaffUserId, request.StaffName, request.Notes);

        await _sessionRepository.UpdateAsync(session, cancellationToken);
        await _violationRepository.UpdateAsync(record, cancellationToken);
        _auditTrail?.Record(new AuditEntry(AuditModules.Session, AuditActions.SessionWrongSlotRelocate, nameof(SlotViolationRecord), record.Id.ToString())
        {
            LotId = record.ParkingLotId,
            Reason = "VehicleRelocatedToPenaltySlot",
            Before = new { slotCode = record.OriginalSlotCode, misplacedSlotCode = record.MisplacedSlotCode },
            After = new
            {
                violationId = record.Id,
                sessionId = session.Id,
                plate = record.LicensePlate,
                targetPenaltySlotCode = record.TargetPenaltySlotCode
            }
        });
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var lotName = await _parkingLotGateway.GetParkingLotNameAsync(record.ParkingLotId, cancellationToken);
        var notification = SessionNotifications.VehicleRelocatedToPenaltySlot(
            session,
            record.OriginalSlotCode,
            record.MisplacedSlotCode,
            record.TargetPenaltySlotCode,
            record.Id,
            lotName,
            record.Type);

        if (notification != null)
        {
            await _notificationSender.SendAsync(notification, cancellationToken);
        }

        return SlotViolationDto.From(record) with { SessionCode = session.SessionCode };
    }
}

// ── Cancel Pending Wrong-Slot Report ─────────────────────────────────────

/// <summary>Cancels a pending wrong-slot report and releases the held penalty-zone slot.</summary>
/// <param name="ViolationId">Violation record identifier.</param>
/// <param name="StaffUserId">Authenticated staff user identifier.</param>
/// <param name="StaffName">Optional staff display name.</param>
/// <param name="Reason">Optional cancellation reason.</param>
public sealed record CancelWrongSlotReportCommand(
    Guid ViolationId,
    Guid StaffUserId,
    string? StaffName,
    string? Reason = null) : IRequest<SlotViolationDto>;

/// <summary>Handles <see cref="CancelWrongSlotReportCommand"/>.</summary>
public sealed class CancelWrongSlotReportCommandHandler : IRequestHandler<CancelWrongSlotReportCommand, SlotViolationDto>
{
    private readonly ISlotViolationRepository _violationRepository;
    private readonly IParkingLotGrpcGateway _parkingLotGateway;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IAuditTrail? _auditTrail;
    private readonly IParkingSessionRepository? _sessionRepository;

    /// <summary>Initializes a new instance of <see cref="CancelWrongSlotReportCommandHandler"/>.</summary>
    public CancelWrongSlotReportCommandHandler(
        ISlotViolationRepository violationRepository,
        IParkingLotGrpcGateway parkingLotGateway,
        IUnitOfWork unitOfWork,
        IAuditTrail? auditTrail = null,
        IParkingSessionRepository? sessionRepository = null)
    {
        _violationRepository = violationRepository;
        _parkingLotGateway = parkingLotGateway;
        _unitOfWork = unitOfWork;
        _auditTrail = auditTrail;
        _sessionRepository = sessionRepository;
    }

    /// <summary>
    /// Releases the held penalty slot in Parking via gRPC and marks the violation record as cancelled.
    /// </summary>
    /// <param name="request">Cancel command.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated <see cref="SlotViolationDto"/>.</returns>
    public async Task<SlotViolationDto> Handle(CancelWrongSlotReportCommand request, CancellationToken cancellationToken)
    {
        var record = await _violationRepository.GetByIdAsync(request.ViolationId, cancellationToken)
            ?? throw new NotFoundException("Không tìm thấy hồ sơ vi phạm đậu sai vị trí.");

        if (record.Status != ViolationRelocationStatus.PendingRelocation)
        {
            throw new ConflictException("Chỉ có thể hủy hồ sơ đang chờ di dời.");
        }

        var releaseResult = await _parkingLotGateway.ReleasePenaltyHoldAsync(
            record.ParkingLotId,
            record.TargetPenaltySlotId,
            cancellationToken);

        if (!releaseResult.Success)
        {
            throw new BadRequestException(releaseResult.Message);
        }

        record.Cancel(request.StaffUserId, request.StaffName, request.Reason);
        await _violationRepository.UpdateAsync(record, cancellationToken);

        if (record.Type == ViolationType.WrongSlot)
        {
            var session = record.Session ?? (_sessionRepository != null
                ? await _sessionRepository.GetByIdAsync(record.SessionId, cancellationToken)
                : null);

            if (session != null)
            {
                session.ClearWrongSlotReported();
                if (_sessionRepository != null)
                {
                    await _sessionRepository.UpdateAsync(session, cancellationToken);
                }
            }
        }

        _auditTrail?.Record(new AuditEntry(AuditModules.Session, AuditActions.SessionWrongSlotCancel, nameof(SlotViolationRecord), record.Id.ToString())
        {
            LotId = record.ParkingLotId,
            Reason = request.Reason ?? "StaffCancelled",
            After = new { violationId = record.Id, targetPenaltySlotCode = record.TargetPenaltySlotCode }
        });
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return SlotViolationDto.From(record);
    }
}

// ── Queries ──────────────────────────────────────────────────────────────

/// <summary>Lists wrong-slot violation records for a parking lot, optionally filtered by status and type.</summary>
/// <param name="ParkingLotId">Parking lot identifier.</param>
/// <param name="Status">Optional relocation status filter.</param>
/// <param name="Type">Optional violation type filter.</param>
public sealed record GetSlotViolationsQuery(
    Guid ParkingLotId,
    ViolationRelocationStatus? Status = null,
    ViolationType? Type = null) : IRequest<IReadOnlyList<SlotViolationDto>>;

/// <summary>Handles <see cref="GetSlotViolationsQuery"/>.</summary>
public sealed class GetSlotViolationsQueryHandler : IRequestHandler<GetSlotViolationsQuery, IReadOnlyList<SlotViolationDto>>
{
    private readonly ISlotViolationRepository _violationRepository;

    /// <summary>Initializes a new instance of <see cref="GetSlotViolationsQueryHandler"/>.</summary>
    public GetSlotViolationsQueryHandler(ISlotViolationRepository violationRepository)
    {
        _violationRepository = violationRepository;
    }

    /// <summary>Returns violation records for the specified lot.</summary>
    /// <param name="request">Query parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of <see cref="SlotViolationDto"/>.</returns>
    public async Task<IReadOnlyList<SlotViolationDto>> Handle(GetSlotViolationsQuery request, CancellationToken cancellationToken)
    {
        var items = request.Type.HasValue
            ? await _violationRepository.ListByLotAsync(request.ParkingLotId, request.Status, request.Type, cancellationToken)
            : await _violationRepository.ListByLotAsync(request.ParkingLotId, request.Status, cancellationToken);
        return items.Select(SlotViolationDto.From).ToList();
    }
}

/// <summary>Lists wrong-slot violation records associated with a single parking session.</summary>
/// <param name="SessionId">Parking session identifier.</param>
public sealed record GetSessionViolationsQuery(Guid SessionId) : IRequest<IReadOnlyList<SlotViolationDto>>;

/// <summary>Handles <see cref="GetSessionViolationsQuery"/>.</summary>
public sealed class GetSessionViolationsQueryHandler : IRequestHandler<GetSessionViolationsQuery, IReadOnlyList<SlotViolationDto>>
{
    private readonly ISlotViolationRepository _violationRepository;

    /// <summary>Initializes a new instance of <see cref="GetSessionViolationsQueryHandler"/>.</summary>
    public GetSessionViolationsQueryHandler(ISlotViolationRepository violationRepository)
    {
        _violationRepository = violationRepository;
    }

    /// <summary>Returns violation records for the specified session.</summary>
    /// <param name="request">Query parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of <see cref="SlotViolationDto"/>.</returns>
    public async Task<IReadOnlyList<SlotViolationDto>> Handle(GetSessionViolationsQuery request, CancellationToken cancellationToken)
    {
        var items = await _violationRepository.ListBySessionAsync(request.SessionId, cancellationToken);
        return items.Select(SlotViolationDto.From).ToList();
    }
}
