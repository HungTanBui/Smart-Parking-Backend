using FluentValidation;
using MediatR;
using SmartParking.Session.Application.Common.Exceptions;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckIn;
using SmartParking.Session.Domain.Enums;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Features.Sessions.Commands.ConfirmCheckOut;

public sealed record ConfirmCheckOutCommand(
    Guid? SessionId,
    string EntryLicensePlate,
    string ExitLicensePlate,
    string? AssignedSlot,
    double Confidence,
    long? TotalFeeVnd,
    byte[]? FullImageBytes,
    string? FullImageContentType,
    string? CroppedPlateDataUrl,
    Guid? ParkingLotId = null,
    Guid? StaffUserId = null,
    string? StaffName = null) : IRequest<ParkingSessionDto>;

public class ConfirmCheckOutCommandValidator : AbstractValidator<ConfirmCheckOutCommand>
{
    public ConfirmCheckOutCommandValidator()
    {
        RuleFor(x => x.ExitLicensePlate)
            .NotEmpty().WithMessage("Biển số xe ra không được để trống.")
            .MaximumLength(20).WithMessage("Biển số xe tối đa 20 ký tự.");
    }
}

public class ConfirmCheckOutCommandHandler : IRequestHandler<ConfirmCheckOutCommand, ParkingSessionDto>
{
    private readonly IParkingSessionRepository _sessionRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ISessionImageStorage _imageStorage;
    private readonly IParkingLotGrpcGateway _parkingLotGateway;

    public ConfirmCheckOutCommandHandler(
        IParkingSessionRepository sessionRepository,
        IUnitOfWork unitOfWork,
        ISessionImageStorage imageStorage,
        IParkingLotGrpcGateway parkingLotGateway)
    {
        _sessionRepository = sessionRepository;
        _unitOfWork = unitOfWork;
        _imageStorage = imageStorage;
        _parkingLotGateway = parkingLotGateway;
    }

    public async Task<ParkingSessionDto> Handle(ConfirmCheckOutCommand request, CancellationToken cancellationToken)
    {
        Domain.Entities.ParkingSession? session = null;

        if (request.SessionId.HasValue && request.SessionId.Value != Guid.Empty)
        {
            session = await _sessionRepository.GetByIdAsync(request.SessionId.Value, cancellationToken);
        }

        if (session == null && !string.IsNullOrWhiteSpace(request.EntryLicensePlate))
        {
            var normEntry = LicensePlateNormalizer.Normalize(request.EntryLicensePlate);
            session = await _sessionRepository.GetActiveByNormalizedPlateAsync(normEntry, request.ParkingLotId, cancellationToken);
        }

        if (session == null && !string.IsNullOrWhiteSpace(request.ExitLicensePlate))
        {
            var normExit = LicensePlateNormalizer.Normalize(request.ExitLicensePlate);
            session = await _sessionRepository.GetActiveByNormalizedPlateAsync(normExit, request.ParkingLotId, cancellationToken);
        }

        if (session == null && !string.IsNullOrWhiteSpace(request.AssignedSlot))
        {
            session = await _sessionRepository.GetActiveBySlotCodeAsync(request.AssignedSlot, request.ParkingLotId, cancellationToken);
        }

        if (session == null)
        {
            throw new NotFoundException(
                $"Không tìm thấy phiên đỗ xe đang hoạt động cho biển số '{request.EntryLicensePlate ?? request.ExitLicensePlate}' tại bãi đỗ này.");
        }

        if (request.ParkingLotId.HasValue && request.ParkingLotId.Value != Guid.Empty && session.ParkingLotId != request.ParkingLotId.Value)
        {
            throw new ConflictException("Phiên đỗ xe này thuộc bãi đỗ khác, không thể Check-out tại bãi đỗ hiện tại.");
        }

        if (session.Status != ParkingSessionStatus.Active)
        {
            throw new ConflictException("Phiên đỗ xe này đã được Check-out trước đó.");
        }

        // 1. Upload Exit Full Image & Exit Cropped Plate Image
        string? exitFullPath = null;
        if (request.FullImageBytes is { Length: > 0 })
        {
            exitFullPath = await _imageStorage.UploadAsync(
                session.Id,
                "exit-full",
                request.FullImageBytes,
                request.FullImageContentType ?? "image/jpeg",
                cancellationToken);
        }

        string? exitPlatePath = null;
        var croppedBytes = ConfirmCheckInCommandHandler.TryDecodeDataUrl(request.CroppedPlateDataUrl, out var croppedContentType);
        if (croppedBytes is { Length: > 0 })
        {
            exitPlatePath = await _imageStorage.UploadAsync(
                session.Id,
                "exit-plate",
                croppedBytes,
                croppedContentType,
                cancellationToken);
        }
        else if (!string.IsNullOrWhiteSpace(exitFullPath))
        {
            exitPlatePath = exitFullPath;
        }

        // 2. Complete session in Domain
        session.CompleteCheckOut(
            exitLicensePlate: request.ExitLicensePlate,
            exitFullImagePath: exitFullPath,
            exitCroppedPlatePath: exitPlatePath,
            exitConfidence: request.Confidence,
            checkOutStaffId: request.StaffUserId,
            checkOutStaffName: request.StaffName,
            overriddenFeeVnd: request.TotalFeeVnd);

        await _sessionRepository.UpdateAsync(session, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        // 3. Release slot in Parking Service via gRPC (triggers SignalR broadcast to 3D/2D map)
        await _parkingLotGateway.ReleaseSlotAsync(
            session.SlotId,
            session.SlotCode,
            session.ParkingLotId,
            session.Id,
            cancellationToken);

        return ParkingSessionDto.From(session);
    }
}
