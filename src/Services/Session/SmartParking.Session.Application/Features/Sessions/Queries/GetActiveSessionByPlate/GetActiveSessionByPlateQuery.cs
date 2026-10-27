using MediatR;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Entities;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetActiveSessionByPlate;

public sealed record GetActiveSessionByPlateQuery(
    string? LicensePlate,
    string? SlotCode = null,
    Guid? ParkingLotId = null) : IRequest<ParkingSessionDto?>;

public class GetActiveSessionByPlateQueryHandler : IRequestHandler<GetActiveSessionByPlateQuery, ParkingSessionDto?>
{
    private readonly IParkingSessionRepository _sessionRepository;
    private readonly ISessionImageStorage _imageStorage;

    public GetActiveSessionByPlateQueryHandler(
        IParkingSessionRepository sessionRepository,
        ISessionImageStorage imageStorage)
    {
        _sessionRepository = sessionRepository;
        _imageStorage = imageStorage;
    }

    public async Task<ParkingSessionDto?> Handle(GetActiveSessionByPlateQuery request, CancellationToken cancellationToken)
    {
        ParkingSession? session = null;

        var normalized = LicensePlateNormalizer.Normalize(request.LicensePlate);
        if (!string.IsNullOrWhiteSpace(normalized))
        {
            session = await _sessionRepository.GetActiveByNormalizedPlateAsync(
                normalized,
                request.ParkingLotId,
                cancellationToken);
        }

        if (session == null && !string.IsNullOrWhiteSpace(request.SlotCode))
        {
            session = await _sessionRepository.GetActiveBySlotCodeAsync(
                request.SlotCode,
                request.ParkingLotId,
                cancellationToken);
        }

        if (session == null)
        {
            return null;
        }

        var dto = ParkingSessionDto.From(session);

        var storedEntryFull = !string.IsNullOrWhiteSpace(session.EntryFullImagePath)
            ? await _imageStorage.DownloadAsync(session.EntryFullImagePath, cancellationToken)
            : null;
        var storedEntryPlate = !string.IsNullOrWhiteSpace(session.EntryCroppedPlatePath)
            ? await _imageStorage.DownloadAsync(session.EntryCroppedPlatePath, cancellationToken)
            : storedEntryFull;

        if (storedEntryFull != null)
        {
            dto = dto with
            {
                EntryFullImageUrl = $"data:{storedEntryFull.ContentType};base64,{Convert.ToBase64String(storedEntryFull.Bytes)}",
                EntryCroppedPlateUrl = storedEntryPlate != null
                    ? $"data:{storedEntryPlate.ContentType};base64,{Convert.ToBase64String(storedEntryPlate.Bytes)}"
                    : $"data:{storedEntryFull.ContentType};base64,{Convert.ToBase64String(storedEntryFull.Bytes)}"
            };
        }

        return dto;
    }
}
