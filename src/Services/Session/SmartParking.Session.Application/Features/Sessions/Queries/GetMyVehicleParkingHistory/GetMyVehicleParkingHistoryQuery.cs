using MediatR;
using SmartParking.Session.Application.Common.Interfaces;
using SmartParking.Session.Application.DTOs;
using SmartParking.Session.Domain.Interfaces;
using SmartParking.Session.Domain.ValueObjects;

namespace SmartParking.Session.Application.Features.Sessions.Queries.GetMyVehicleParkingHistory;

/// <summary>Reads an authenticated owner's previous stays for one vehicle.</summary>
public sealed record GetMyVehicleParkingHistoryQuery(Guid OwnerId, string Plate, int Page) : IRequest<MyVehicleParkingHistoryDto>;

/// <summary>One completed stay in the vehicle's parking history.</summary>
public sealed record MyVehicleParkingHistoryItem(
    Guid Id, Guid LotId, string? LotName, string SlotCode, DateTime EntryTimeUtc, DateTime? ExitTimeUtc,
    string Duration, long? FeeVnd);

/// <summary>A page of the signed-in owner's completed parking sessions.</summary>
public sealed record MyVehicleParkingHistoryDto(IReadOnlyList<MyVehicleParkingHistoryItem> Items, bool HasMore);

/// <summary>Builds the authenticated customer's vehicle history.</summary>
public sealed class GetMyVehicleParkingHistoryHandler(IParkingSessionRepository sessions, IParkingLotGrpcGateway lots)
    : IRequestHandler<GetMyVehicleParkingHistoryQuery, MyVehicleParkingHistoryDto>
{
    private const int PageSize = 5;

    /// <summary>Loads the requested vehicle's completed sessions, newest first.</summary>
    /// <param name="request">Owner, license plate and one-based page.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Completed sessions and whether a next page exists.</returns>
    public async Task<MyVehicleParkingHistoryDto> Handle(
        GetMyVehicleParkingHistoryQuery request, CancellationToken cancellationToken)
    {
        var plate = LicensePlateNormalizer.Normalize(request.Plate);
        if (plate.Length == 0) return new MyVehicleParkingHistoryDto([], false);

        var offset = (Math.Clamp(request.Page, 1, int.MaxValue / PageSize) - 1) * PageSize;
        var results = await sessions.GetCompletedByOwnerAndPlateAsync(
            request.OwnerId, plate, offset, PageSize + 1, cancellationToken);
        var page = results.Take(PageSize).ToArray();
        var names = await Task.WhenAll(page.Select(session => session.ParkingLotId).Distinct()
            .Select(async id => (Id: id, Name: await lots.GetParkingLotNameAsync(id, cancellationToken))));
        var lotNames = names.ToDictionary(lot => lot.Id, lot => lot.Name);

        return new MyVehicleParkingHistoryDto(page.Select(session => new MyVehicleParkingHistoryItem(
            session.Id, session.ParkingLotId, lotNames[session.ParkingLotId], session.SlotCode, session.EntryTimeUtc,
            session.ExitTimeUtc, ParkingSessionDto.DurationText(session),
            session.FeePendingReconciliation ? null : session.TotalFeeVnd)).ToArray(), results.Count > PageSize);
    }
}
